using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    public enum NoteState { Pending, Holding, Hit, Miss }
    public enum Judgement { Perfect, Good, Miss, HoldComplete, HoldBreak, HoldStart }

    public readonly struct HandSample
    {
        public readonly bool Tracked, Pressed;
        public readonly Vector3 Position, Previous;
        public readonly float DeltaSeconds;
        public readonly Vector3 Velocity;
        public HandSample(bool tracked, Vector3 position, Vector3 previous, float deltaSeconds, bool pressed = false)
            : this(tracked, position, previous, deltaSeconds,
                deltaSeconds > 0 ? (position - previous) / deltaSeconds : Vector3.zero, pressed) { }
        public HandSample(bool tracked, Vector3 position, Vector3 previous, float deltaSeconds, Vector3 velocity, bool pressed = false)
        { Tracked = tracked; Position = position; Previous = previous; DeltaSeconds = deltaSeconds; Velocity = velocity; Pressed = pressed; }
    }

    public sealed class HandVelocityAverage
    {
        public const double WindowSeconds = .04;
        const double MaximumSampleGapSeconds = .1;

        struct Sample
        {
            public readonly double Seconds;
            public readonly Vector3 Position;
            public Sample(double seconds, Vector3 position) { Seconds = seconds; Position = position; }
        }

        readonly List<Sample> samples = new List<Sample>(8);

        public Vector3 Add(double seconds, Vector3 position, bool continuous)
        {
            if (!continuous || samples.Count > 0 &&
                (seconds <= samples[samples.Count - 1].Seconds || seconds - samples[samples.Count - 1].Seconds >= MaximumSampleGapSeconds))
                Reset();

            samples.Add(new Sample(seconds, position));
            double cutoff = seconds - WindowSeconds;
            while (samples.Count > 2 && samples[1].Seconds <= cutoff)
                samples.RemoveAt(0);

            Vector3 integratedVelocity = Vector3.zero;
            double integratedSeconds = 0;
            for (int index = 1; index < samples.Count; index++)
            {
                Sample previous = samples[index - 1], current = samples[index];
                double interval = current.Seconds - previous.Seconds;
                double overlap = current.Seconds - System.Math.Max(previous.Seconds, cutoff);
                if (interval <= 0 || overlap <= 0) continue;
                integratedVelocity += (current.Position - previous.Position) * (float)(overlap / interval);
                integratedSeconds += overlap;
            }

            return integratedSeconds > 0 ? integratedVelocity / (float)integratedSeconds : Vector3.zero;
        }

        public void Reset() => samples.Clear();
    }

    // Pure gameplay state: the same judge is used by real devices, XRI simulation, and tests.
    public sealed class RhythmJudge
    {
        public const double HitWindow = .100, PerfectWindow = .065;
        public const double HoldGraceSeconds = .3;
        public const float HitRadius = .14f;
        public const float DefaultHoldJudgementRadius = .18f, MinHoldJudgementRadius = .05f, MaxHoldJudgementRadius = .5f;
        public const float DefaultTapPredictionSeconds = .25f, MinimumTapPredictionSpeed = .25f;
        public const float DefaultFlickHitRadius = .30f, MinFlickHitRadius = .05f, MaxFlickHitRadius = .5f;
        public const float DefaultFlickDirectionToleranceDegrees = 60f;
        public const float MinFlickDirectionToleranceDegrees = 15f, MaxFlickDirectionToleranceDegrees = 90f;
        const double TimingEpsilon = 1e-9;

        struct HoldContact
        {
            public double LastSampleSeconds, Frontier;
            public bool RightHand;
        }

        struct HeadCandidate
        {
            public double Seconds, Error;
            public bool RightHand;
            public HoldContact Contact;
            public (Judgement Result, double Seconds)? HoldEnd;
        }

        public readonly Beatmap Map;
        public readonly float Reach;
        public readonly float Stride;
        public readonly float TapPredictionSeconds;
        // Radius for Flick-headed Holds and their hidden path samples only.
        public readonly float FlickHitRadius;
        public readonly float FlickDirectionToleranceDegrees;
        public readonly float HoldJudgementRadius;
        public NoteState[] States { get; }
        public int Score { get; private set; }
        public int MaxScore { get; }
        public ChartScore Result => new ChartScore(Score, MaxScore);
        // Pending notes (including a hold in progress) still have full potential.
        // A failed hold head and a broken path both count once in HoldMiss.
        public ChartScore LiveResult => new ChartScore(MaxScore
            - (TapMiss + FlickMiss) * ChartScore.HitPoints
            - Good * (ChartScore.HitPoints - ChartScore.GoodPoints)
            - HoldMiss * ChartScore.HoldPoints, MaxScore);
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Perfect { get; private set; }
        public int Good { get; private set; }
        public int Misses { get; private set; }
        public int TapPerfect { get; private set; }
        public int TapGood { get; private set; }
        public int TapMiss { get; private set; }
        public int FlickPerfect { get; private set; }
        public int FlickGood { get; private set; }
        public int FlickMiss { get; private set; }
        public int HoldPerfect { get; private set; }
        public int HoldGood { get; private set; }
        public int HoldMiss { get; private set; }
        public int HoldsCompleted { get; private set; }
        public int HoldsBroken { get; private set; }
        // Only stationary Holds sustain on contact. A moving ribbon needs a physical strike.
        internal readonly List<int> MovingHolds = new List<int>(2);
        public bool LeftOnHold { get; private set; }
        public bool RightOnHold { get; private set; }
        public event Action<int, Judgement> Judged;
        public double JudgementSeconds { get; private set; }
        public double AutoplayEventSeconds { get; private set; }
        List<(double seconds, int index, bool tail)> autoplayEvents;
        int nextAutoplayEvent;
        readonly List<HoldFlicks> autoplayHolds = new List<HoldFlicks>(2);
        readonly HeadCandidate?[] candidates;
        readonly HoldContact[] contacts;
        readonly HoldPath[] paths;
        readonly double approachSeconds;
        HandSample previousLeft, previousRight;
        internal HoldPath Path(int index) => paths[index];
        internal double HoldFrontier(int index) => paths[index].Flicks?.RibbonStart ?? candidates[index]?.Contact.Frontier ??
            (States[index] == NoteState.Holding ? contacts[index].Frontier : paths[index].Start);
        internal double VisibleEnd(int index, double seconds) => Math.Min(paths[index].End, seconds + approachSeconds);
        public bool LastContactWasRight(int index) => contacts[index].RightHand;
        double previousTime = double.NegativeInfinity;

        public RhythmJudge(Beatmap map, float reach, float? stride = null, float? tapPredictionSeconds = null,
            float? flickHitRadius = null, float? flickDirectionToleranceDegrees = null, float? holdJudgementRadius = null,
            double? approachSeconds = null)
        {
            Map = map; Reach = reach; Stride = stride ?? reach;
            MaxScore = ChartScore.MaximumFor(map);
            TapPredictionSeconds = Mathf.Max(0, tapPredictionSeconds ?? DefaultTapPredictionSeconds);
            FlickHitRadius = Mathf.Clamp(flickHitRadius ?? DefaultFlickHitRadius, MinFlickHitRadius, MaxFlickHitRadius);
            FlickDirectionToleranceDegrees = Mathf.Clamp(flickDirectionToleranceDegrees ?? DefaultFlickDirectionToleranceDegrees,
                MinFlickDirectionToleranceDegrees, MaxFlickDirectionToleranceDegrees);
            HoldJudgementRadius = Mathf.Clamp(holdJudgementRadius ?? DefaultHoldJudgementRadius,
                MinHoldJudgementRadius, MaxHoldJudgementRadius);
            States = new NoteState[map.Notes.Length];
            candidates = new HeadCandidate?[States.Length];
            contacts = new HoldContact[States.Length];
            paths = new HoldPath[States.Length];
            this.approachSeconds = approachSeconds ?? map.ApproachSeconds;
            for (int index = 0; index < paths.Length; index++)
                if (map.Notes[index].Hold.Length > 1) paths[index] = new HoldPath(map, map.Notes[index], reach, Stride, FlickHitRadius);
        }

        // Hold sweeps use the last sample too. In a moving first-person stage
        // its old chart coordinates would include the camera's translation/yaw.
        internal void StepMovingStage(double seconds, HandSample left, HandSample right)
        {
            static HandSample Previous(HandSample hand) =>
                new HandSample(hand.Tracked && hand.DeltaSeconds > 0, hand.Previous, hand.Previous, 0);
            previousLeft = Previous(left);
            previousRight = Previous(right);
            Step(seconds, left, right);
        }

        public void Step(double seconds, HandSample left, HandSample right)
        {
            MovingHolds.Clear();
            LeftOnHold = RightOnHold = false;
            if (seconds < previousTime) return;
            previousTime = seconds;
            // Complete existing holds before judging a new head at their end beat.
            for (int i = 0; i < States.Length; i++)
            {
                var note = Map.Notes[i];
                if (States[i] == NoteState.Holding)
                {
                    var result = FollowHold(i, seconds, left, right, ref contacts[i], out bool leftContact, out bool rightContact);
                    if (result.HasValue) EndHold(i, result.Value, seconds);
                    else
                    {
                        LeftOnHold |= leftContact;
                        RightOnHold |= rightContact;
                    }
                }
                else if (States[i] == NoteState.Hit && paths[i]?.Flicks is HoldFlicks tail && !tail.Cleared &&
                    seconds <= paths[i].End + HoldGraceSeconds)
                {
                    // The last group can score before the hand reaches its end.
                    // Finish drawing that stroke without scoring or vibrating twice.
                    double previous = contacts[i].LastSampleSeconds;
                    tail.Touch(previousLeft, left, previousRight, right, previous, seconds, approachSeconds);
                    contacts[i].LastSampleSeconds = seconds;
                }
                else if (note.Hold.Length > 1 && candidates[i] is HeadCandidate candidate && !candidate.HoldEnd.HasValue)
                {
                    var result = FollowHold(i, seconds, left, right, ref candidate.Contact, out _, out _);
                    if (result.HasValue) candidate.HoldEnd = (result.Value, seconds);
                    candidates[i] = candidate;
                }
            }
            SelectHeads(seconds, left, right);

            for (int index = 0; index < States.Length; index++)
            {
                if (States[index] == NoteState.Holding && paths[index].Flicks != null) MovingHolds.Add(index);
                if (States[index] != NoteState.Pending) continue;
                double offset = seconds - Map.BeatToSeconds(Map.Notes[index].Beat);
                if (candidates[index] is HeadCandidate candidate)
                {
                    if (offset + TimingEpsilon < candidate.Error) continue;
                    candidates[index] = null;
                    bool perfect = IsFlick(Map.Notes[index]) || candidate.Error <= PerfectWindow + TimingEpsilon;
                    HitHead(index, perfect, candidate.Seconds, candidate.RightHand);
                    if (States[index] == NoteState.Holding)
                    {
                        contacts[index] = candidate.Contact;
                        if (candidate.HoldEnd is { } end) EndHold(index, end.Result, end.Seconds);
                    }
                }
                else if (offset > HitWindow + TimingEpsilon)
                {
                    States[index] = NoteState.Miss; Combo = 0; Misses++; Publish(index, Judgement.Miss, seconds);
                }
            }
            previousLeft = left;
            previousRight = right;
        }

        void RememberHit(int index, double error, double seconds, bool rightHand, HandSample hand)
        {
            if (paths[index]?.Flicks is HoldFlicks chain)
            {
                // The first contact spends the head. A closer timing sample
                // cannot win it back or trigger a second head impulse.
                contacts[index].LastSampleSeconds = seconds;
                HitHead(index, false, seconds, rightHand);
                chain.Start(hand, seconds, approachSeconds, rightHand);
                if (chain.Complete) EndHold(index, Judgement.HoldComplete, seconds);
                return;
            }
            candidates[index] = new HeadCandidate
            {
                Seconds = seconds, Error = error, RightHand = rightHand,
                Contact = candidates[index]?.Contact ?? BeginContact(index, seconds, rightHand),
                HoldEnd = candidates[index]?.HoldEnd
            };
        }

        // Two choices per hand suffice: if both prefer the same head, only
        // the hand giving it up needs a fallback. Keep ties in chart order.
        struct HandChoices
        {
            public (int Index, double Error, float Distance)? Best, Other;

            public void Offer(int index, double error, float distance)
            {
                bool BetterThan((int Index, double Error, float Distance)? other) =>
                    !other.HasValue || error < other.Value.Error ||
                    (error == other.Value.Error && distance < other.Value.Distance);

                if (BetterThan(Best))
                {
                    Other = Best;
                    Best = (index, error, distance);
                }
                else if (BetterThan(Other))
                    Other = (index, error, distance);
            }
        }

        void SelectHeads(double seconds, HandSample left, HandSample right)
        {
            if (!left.Tracked && !right.Tracked) return;
            HandChoices leftTaps = default, rightTaps = default, leftHolds = default, rightHolds = default;
            for (int i = 0; i < States.Length; i++)
            {
                if (States[i] != NoteState.Pending) continue;
                var note = Map.Notes[i];
                double error = Math.Abs(seconds - Map.BeatToSeconds(note.Beat));
                if (error > HitWindow + TimingEpsilon ||
                    (candidates[i] is HeadCandidate prior && error >= prior.Error - TimingEpsilon)) continue;

                var target = Map.WorldPosition(note, note.Beat, Reach, Stride);
                bool leftMatches = TryHead(note, left, target, out float leftDistance);
                bool rightMatches = TryHead(note, right, target, out float rightDistance);
                if (paths[i] != null)
                {
                    if (leftMatches) leftHolds.Offer(i, error, leftDistance);
                    if (rightMatches) rightHolds.Offer(i, error, rightDistance);
                }
                else if (!note.Swing.HasValue)
                {
                    if (leftMatches) leftTaps.Offer(i, error, leftDistance);
                    if (rightMatches) rightTaps.Offer(i, error, rightDistance);
                }
                else if (leftMatches || rightMatches)
                {
                    // Each standalone Flick is independent of the Tap choice.
                    // If both hands qualify, remember this note only once.
                    bool useRight = rightMatches && (!leftMatches || rightDistance < leftDistance);
                    RememberHit(i, error, seconds, useRight, useRight ? right : left);
                }
            }
            AssignHands(seconds, left, right, leftTaps, rightTaps);
            AssignHands(seconds, left, right, leftHolds, rightHolds);
        }

        void AssignHands(double seconds, HandSample left, HandSample right,
            in HandChoices leftChoices, in HandChoices rightChoices)
        {
            var leftHit = leftChoices.Best;
            var rightHit = rightChoices.Best;
            if (leftHit.HasValue && rightHit.HasValue && leftHit.Value.Index == rightHit.Value.Index)
            {
                var otherLeft = leftChoices.Other;
                var otherRight = rightChoices.Other;
                double leftError = otherLeft?.Error ?? double.PositiveInfinity;
                double rightError = otherRight?.Error ?? double.PositiveInfinity;
                bool giveSharedToRight = leftError != rightError ? leftError < rightError :
                    rightHit.Value.Distance + (otherLeft?.Distance ?? 0) < leftHit.Value.Distance + (otherRight?.Distance ?? 0);
                if (giveSharedToRight) leftHit = otherLeft; else rightHit = otherRight;
            }
            if (leftHit.HasValue) RememberHit(leftHit.Value.Index, leftHit.Value.Error, seconds, false, left);
            if (rightHit.HasValue) RememberHit(rightHit.Value.Index, rightHit.Value.Error, seconds, true, right);
        }

        bool TryHead(Beatmap.Note note, HandSample hand, Vector3 target, out float distance)
        {
            if (!note.Swing.HasValue) return TryTap(hand, target, TapPredictionSeconds, out distance);
            distance = float.PositiveInfinity;
            if (!hand.Tracked || hand.Velocity.magnitude < .3f) return false;

            // Keep the closest approach for hand selection even with a box-shaped hit region.
            distance = DistanceToSegment(target, hand.Previous, hand.Position);
            if (IsFlick(note))
            {
                if (!CrossesFlickBox(Map.HeadRotation(note), hand.Previous - target, hand.Position - target))
                    return false;
            }
            else if (distance > FlickHitRadius) return false; // Hold heads retain their full sphere.

            float minimumDirectionDot = Mathf.Cos(FlickDirectionToleranceDegrees * Mathf.Deg2Rad);
            return Vector3.Dot(hand.Velocity.normalized, Map.WorldSwingDirection(note)) >= minimumDirectionDot;
        }

        static bool CrossesFlickBox(Quaternion rotation, Vector3 from, Vector3 to)
        {
            // Right-handed chart axes in the Unity glyph: X = up (tip),
            // Y = forward (away from the player), Z = left (across the arrow).
            var inverse = Quaternion.Inverse(rotation);
            Vector3 a = inverse * from;
            Vector3 b = inverse * to;
            float enter = 0, exit = 1;
            return Clip(a.y, b.y, .25f) && Clip(a.z, b.z, .40f) && Clip(-a.x, -b.x, .25f);

            // All three slabs must contain the hand at the same point of the swept segment.
            bool Clip(float start, float end, float halfExtent)
            {
                halfExtent += 1e-6f; // Include the faces after float rotation and translation.
                if (start == end) return Mathf.Abs(start) <= halfExtent;
                float t0 = (-halfExtent - start) / (end - start);
                float t1 = ( halfExtent - start) / (end - start);
                enter = Mathf.Max(enter, Mathf.Min(t0, t1));
                exit = Mathf.Min(exit, Mathf.Max(t0, t1));
                return enter <= exit;
            }
        }

        HoldContact BeginContact(int index, double seconds, bool rightHand)
        {
            return new HoldContact
            {
                LastSampleSeconds = seconds,
                Frontier = paths[index]?.Start ?? seconds,
                RightHand = rightHand
            };
        }

        Judgement? FollowHold(int index, double seconds, HandSample left, HandSample right,
            ref HoldContact contact, out bool leftContact, out bool rightContact)
        {
            leftContact = rightContact = false;
            var path = paths[index];
            double deadline = path.End + HoldGraceSeconds;
            if (seconds > deadline + TimingEpsilon) return Judgement.HoldBreak;
            double previous = contact.LastSampleSeconds;
            contact.LastSampleSeconds = seconds;
            bool continuous = seconds - previous < .1;
            if (path.Flicks is HoldFlicks chain)
            {
                contact.RightHand = chain.Touch(previousLeft, left, previousRight, right, previous, seconds, approachSeconds)
                    ?? contact.RightHand;
                if (chain.Complete) return Judgement.HoldComplete;
            }
            else
            {
                // A point with duration has no arc length to subdivide.
                leftContact = path.NearStart(left, HoldJudgementRadius);
                rightContact = path.NearStart(right, HoldJudgementRadius);
                if (leftContact != rightContact) contact.RightHand = rightContact;
                bool held = (leftContact && left.DeltaSeconds > 0 && path.NearStart(previousLeft, HoldJudgementRadius)) ||
                    (rightContact && right.DeltaSeconds > 0 && path.NearStart(previousRight, HoldJudgementRadius));
                if (held && continuous) contact.Frontier += Math.Max(0, seconds - Math.Max(previous, path.Start));
                if (contact.Frontier + TimingEpsilon >= path.End) return Judgement.HoldComplete;
            }
            return seconds + TimingEpsilon >= deadline ? Judgement.HoldBreak : (Judgement?)null;
        }

        void HitHead(int index, bool perfect, double seconds, bool rightHand)
        {
            Combo++; MaxCombo = Math.Max(MaxCombo, Combo);
            contacts[index].RightHand = rightHand;
            if (paths[index] != null)
            {
                States[index] = NoteState.Holding;
                Publish(index, Judgement.HoldStart, seconds);
                return;
            }
            States[index] = NoteState.Hit;
            if (perfect) Perfect++; else Good++;
            Score += perfect ? ChartScore.HitPoints : ChartScore.GoodPoints;
            Publish(index, perfect ? Judgement.Perfect : Judgement.Good, seconds);
        }

        void EndHold(int index, Judgement result, double seconds)
        {
            if (result == Judgement.HoldComplete)
            {
                States[index] = NoteState.Hit; HoldsCompleted++;
                Perfect++; HoldPerfect++; Score += ChartScore.HoldPoints;
            }
            else
            {
                States[index] = NoteState.Miss; Combo = 0; HoldsBroken++;
                Misses++; HoldMiss++;
            }
            Publish(index, result, seconds);
        }

        void Publish(int index, Judgement result, double seconds)
        {
            if (result == Judgement.Perfect || result == Judgement.Good || result == Judgement.Miss)
                CountHeadJudgement(Map.Notes[index], result);
            JudgementSeconds = seconds;
            Judged?.Invoke(index, result);
        }

        static bool IsFlick(Beatmap.Note note) => note.Hold.Length <= 1 && note.Swing.HasValue;

        void CountHeadJudgement(Beatmap.Note note, Judgement result)
        {
            if (note.Hold.Length > 1)
            {
                // Successful starts have their own event and are scored at completion.
                HoldMiss++;
            }
            else if (IsFlick(note))
            {
                if (result == Judgement.Perfect) FlickPerfect++;
                else if (result == Judgement.Good) FlickGood++;
                else FlickMiss++;
            }
            else
            {
                if (result == Judgement.Perfect) TapPerfect++;
                else if (result == Judgement.Good) TapGood++;
                else TapMiss++;
            }
        }

        public void StepAutoplay(double seconds)
        {
            MovingHolds.Clear();
            LeftOnHold = RightOnHold = false;
            if (autoplayEvents == null)
            {
                autoplayEvents = new List<(double seconds, int index, bool tail)>(States.Length);
                for (int index = 0; index < States.Length; index++)
                {
                    var note = Map.Notes[index];
                    autoplayEvents.Add((Map.BeatToSeconds(note.Beat),index,false));
                    if (note.Hold.Length > 1) autoplayEvents.Add((Map.BeatToSeconds(note.EndBeat),index,true));
                }
                autoplayEvents.Sort((left,right) => left.seconds != right.seconds ? left.seconds.CompareTo(right.seconds) :
                    left.tail != right.tail ? right.tail.CompareTo(left.tail) : left.index.CompareTo(right.index));
            }
            while (nextAutoplayEvent < autoplayEvents.Count && autoplayEvents[nextAutoplayEvent].seconds <= seconds)
            {
                var entry = autoplayEvents[nextAutoplayEvent++];
                AutoplayEventSeconds = entry.seconds;
                if (entry.tail)
                {
                    if (paths[entry.index].Flicks is HoldFlicks active)
                    {
                        active.PlayUntil(entry.seconds);
                        autoplayHolds.Remove(active);
                    }
                    EndHold(entry.index, Judgement.HoldComplete, entry.seconds);
                }
                else
                {
                    HitHead(entry.index, true, entry.seconds, Map.Notes[entry.index].RightHand);
                    if (paths[entry.index]?.Flicks is HoldFlicks chain) autoplayHolds.Add(chain);
                }
            }
            foreach (var chain in autoplayHolds) chain.PlayUntil(seconds);
        }

        internal static bool TryTap(HandSample hand, Vector3 target, float prediction, out float distance)
        {
            distance = float.PositiveInfinity;
            if (!hand.Tracked || hand.Velocity.magnitude < MinimumTapPredictionSpeed) return false;
            distance = DistanceToSegment(target, hand.Position, hand.Position + hand.Velocity * prediction);
            return distance <= HitRadius;
        }

        public static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float u = d.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, d) / d.sqrMagnitude) : 0;
            return Vector3.Distance(p, a + u * d);
        }
    }
}
