using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    public enum NoteState { Pending, Holding, Hit, Miss }
    public enum Judgement { Perfect, Good, Miss, HoldComplete, HoldBreak }

    public readonly struct HandSample
    {
        public readonly bool Tracked, Pressed;
        public readonly Vector3 Position, Previous;
        public readonly float DeltaSeconds;
        public HandSample(bool tracked, Vector3 position, Vector3 previous, float deltaSeconds, bool pressed = false)
        { Tracked = tracked; Position = position; Previous = previous; DeltaSeconds = deltaSeconds; Pressed = pressed; }
        public Vector3 Velocity => DeltaSeconds > 0 ? (Position - Previous) / DeltaSeconds : Vector3.zero;
    }

    // Pure gameplay state: the same judge is used by real devices, XRI simulation, and tests.
    public sealed class RhythmJudge
    {
        public const double HitWindow = .14, PerfectWindow = .065, HoldGrace = .12;
        public const float HitRadius = .14f, HoldRadius = .18f;
        public const float DefaultTapPredictionSeconds = .25f, MinimumTapPredictionSpeed = .25f;
        public const float DefaultFlickHitRadius = .25f, MinFlickHitRadius = .05f, MaxFlickHitRadius = .5f;
        public const float DefaultFlickDirectionToleranceDegrees = 60f;
        public const float MinFlickDirectionToleranceDegrees = 15f, MaxFlickDirectionToleranceDegrees = 90f;
        public readonly Beatmap Map;
        public readonly float Reach;
        public readonly float Stride;
        public readonly float TapPredictionSeconds;
        public readonly float FlickHitRadius;
        public readonly float FlickDirectionToleranceDegrees;
        public NoteState[] States { get; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Perfect { get; private set; }
        public int Good { get; private set; }
        public int Misses { get; private set; }
        public int HoldsCompleted { get; private set; }
        public int HoldsBroken { get; private set; }
        public event Action<int, Judgement> Judged;
        public double AutoplayEventSeconds { get; private set; }
        List<(double seconds, int index, bool tail)> autoplayEvents;
        int nextAutoplayEvent;
        readonly double[] lastContact;
        double previousTime = double.NegativeInfinity;

        public RhythmJudge(Beatmap map, float reach, float? stride = null, float? tapPredictionSeconds = null,
            float? flickHitRadius = null, float? flickDirectionToleranceDegrees = null)
        {
            Map = map; Reach = reach; Stride = stride ?? reach;
            TapPredictionSeconds = Mathf.Max(0, tapPredictionSeconds ?? DefaultTapPredictionSeconds);
            FlickHitRadius = Mathf.Clamp(flickHitRadius ?? DefaultFlickHitRadius, MinFlickHitRadius, MaxFlickHitRadius);
            FlickDirectionToleranceDegrees = Mathf.Clamp(flickDirectionToleranceDegrees ?? DefaultFlickDirectionToleranceDegrees,
                MinFlickDirectionToleranceDegrees, MaxFlickDirectionToleranceDegrees);
            States = new NoteState[map.Notes.Length];
            lastContact = new double[States.Length];
        }

        public void Step(double seconds, HandSample left, HandSample right)
        {
            if (seconds < previousTime) return;
            previousTime = seconds;
            double beat = Map.SecondsToBeat(seconds);
            // Complete existing holds before judging a new head at their end beat.
            for (int i = 0; i < States.Length; i++)
            {
                var note = Map.Notes[i];
                if (States[i] == NoteState.Holding)
                {
                    var hand = note.RightHand ? right : left;
                    var target = Map.WorldPosition(note, beat, Reach, Stride);
                    bool contact = hand.Tracked && Vector3.Distance(hand.Position, target) <= HoldRadius;
                    // Check elapsed gap before accepting a recovered contact after a long frame stall.
                    if (seconds - lastContact[i] > HoldGrace)
                    {
                        States[i] = NoteState.Miss; Combo = 0; HoldsBroken++; Judged?.Invoke(i, Judgement.HoldBreak);
                    }
                    else
                    {
                        if (contact) lastContact[i] = seconds;
                        if (seconds >= Map.BeatToSeconds(note.EndBeat))
                            CompleteHold(i);
                    }
                }
                else if (States[i] == NoteState.Pending && seconds - Map.BeatToSeconds(note.Beat) > HitWindow)
                {
                    States[i] = NoteState.Miss; Combo = 0; Misses++; Judged?.Invoke(i, Judgement.Miss);
                }
            }
            JudgeHand(seconds, beat, false, left);
            JudgeHand(seconds, beat, true, right);
        }

        void JudgeHand(double seconds, double beat, bool rightHand, HandSample hand)
        {
            if (!hand.Tracked) return;
            int best = -1; double bestError = double.MaxValue;
            bool bestIsTap = false;
            for (int i = 0; i < States.Length; i++)
            {
                var note = Map.Notes[i];
                if (States[i] != NoteState.Pending || note.RightHand != rightHand) continue;
                double error = Math.Abs(seconds - Map.BeatToSeconds(note.Beat));
                if (error > HitWindow || error >= bestError) continue;
                var target = Map.WorldPosition(note, note.Beat, Reach, Stride);
                bool isTap = !note.Swing.HasValue && note.Hold.Length <= 1;
                var velocity = hand.Velocity;
                if (isTap)
                {
                    if (velocity.magnitude < MinimumTapPredictionSpeed) continue;
                    var predictedPosition = hand.Position + velocity * TapPredictionSeconds;
                    if (DistanceToSegment(target, hand.Position, predictedPosition) > HitRadius) continue;
                }
                else
                {
                    if (note.Swing.HasValue)
                    {
                        if (DistanceToSegment(target, hand.Previous, hand.Position) > FlickHitRadius) continue;
                        float minimumDirectionDot = Mathf.Cos(FlickDirectionToleranceDegrees * Mathf.Deg2Rad);
                        if (velocity.magnitude < .3f ||
                            Vector3.Dot(velocity.normalized, Map.WorldSwingDirection(note)) < minimumDirectionDot) continue;
                    }
                    else
                    {
                        if (DistanceToSegment(target, hand.Previous, hand.Position) > HitRadius) continue;
                        if (!hand.Pressed && velocity.magnitude < MinimumTapPredictionSpeed) continue;
                    }
                }
                best = i; bestError = error; bestIsTap = isTap;
            }
            if (best < 0) return;
            HitHead(best, bestIsTap || bestError <= PerfectWindow, seconds);
        }

        void HitHead(int best, bool perfect, double seconds)
        {
            if (perfect) Perfect++; else Good++;
            Score += perfect ? 1000 : 600;
            Combo++; MaxCombo = Math.Max(MaxCombo, Combo);
            States[best] = Map.Notes[best].Hold.Length > 1 ? NoteState.Holding : NoteState.Hit;
            // An early head does not consume hold grace before the hold actually begins.
            lastContact[best] = Math.Max(seconds, Map.BeatToSeconds(Map.Notes[best].Beat));
            Judged?.Invoke(best, perfect ? Judgement.Perfect : Judgement.Good);
        }

        void CompleteHold(int index)
        {
            States[index] = NoteState.Hit; HoldsCompleted++; Score += 500;
            Judged?.Invoke(index, Judgement.HoldComplete);
        }

        public void StepAutoplay(double seconds)
        {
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
                if (entry.tail) CompleteHold(entry.index); else HitHead(entry.index,true,entry.seconds);
            }
        }

        public static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float u = d.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, d) / d.sqrMagnitude) : 0;
            return Vector3.Distance(p, a + u * d);
        }
    }
}
