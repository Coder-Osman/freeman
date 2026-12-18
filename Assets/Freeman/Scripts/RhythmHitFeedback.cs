using System;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics.OpenXR;
using UnityEngine.XR.OpenXR.Input;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace Freeman
{
    public interface IRhythmHapticOutput
    {
        // Acceptance by the runtime is not proof of physical actuator motion.
        bool Send(bool rightHand, float amplitude, float duration);
        void Stop(bool rightHand);
    }

    public sealed class XriRhythmHapticOutput : IRhythmHapticOutput
    {
        readonly HapticImpulsePlayer left, right;
        public XriRhythmHapticOutput(HapticImpulsePlayer left, HapticImpulsePlayer right)
        { this.left = left; this.right = right; }
        public bool Send(bool rightHand, float amplitude, float duration)
        {
            var player = rightHand ? right : left;
            return player != null && player.isActiveAndEnabled && player.SendHapticImpulse(amplitude, duration);
        }

        public void Stop(bool rightHand)
        {
            var player = rightHand ? right : left;
            if (!player) return;
            if (player.hapticOutput.GetChannelGroup()?.GetChannel() is OpenXRHapticImpulseChannel channel &&
                channel.hapticAction != null && channel.device != null)
            {
                OpenXRInput.StopHaptics(channel.hapticAction, channel.device);
                return;
            }
            var node = rightHand ? UnityEngine.XR.XRNode.RightHand : UnityEngine.XR.XRNode.LeftHand;
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid) device.StopHaptics();
        }
    }

    // Owns only feedback. Neither particles nor haptics can move scoring targets.
    public sealed class RhythmHitFeedback : IDisposable
    {
        public const int PoolCapacity = 32, ParticlesPerSlot = 12;
        public const float FlickAlong = 1.65f, FlickAcross = .70f;
        const double StrikeDuration = .30;
        const float HoldPulseDuration = .05f;
        const double HoldPulseInterval = .035;

        public static float SourceSpawnRadius(Request request, Vector3 offset)
        {
            if (!request.Note.Swing.HasValue || request.Complete) return offset.magnitude;
            var along = request.Direction * Vector3.Dot(offset, request.Direction);
            return (along / FlickAlong + (offset - along) / FlickAcross).magnitude;
        }

        [Serializable]
        public sealed class Settings
        {
            public bool hapticsEnabled = true;
            [Range(0, 2)] public float masterStrength = 1;
            [Range(0, 1)] public float tapAmplitude = .60f;
            [Range(0, .05f)] public float tapDuration = .035f;
            [Range(0, 1)] public float flickAmplitude = .60f;
            [Range(0, .05f)] public float flickDuration = .05f;
            [Range(0, 1)] public float holdSustainAmplitude = .12f;
            [Range(0, 1)] public float holdCompleteAmplitude = .25f;
            [Range(0, .05f)] public float holdCompleteDuration = .025f;
            public bool particlesEnabled = true;

            internal float Amplitude(float value, bool good) => hapticsEnabled
                ? Mathf.Clamp01(value * Mathf.Clamp(masterStrength, 0, 2) * (good ? .75f : 1)) : 0;
        }

        public readonly struct Request
        {
            public readonly int NoteIndex;
            public readonly Beatmap.Note Note;
            public readonly Judgement Judgement;
            public readonly double SongSeconds;
            public readonly Vector3 Position, Direction, Normal;
            public readonly Quaternion PlaneRotation;
            public readonly Color Color;
            public readonly bool RightHand;
            public bool Complete => Judgement == Judgement.HoldComplete;
            public Request(int index, Beatmap.Note note, Judgement judgement, double seconds,
                Vector3 position, Quaternion planeRotation, Vector3 direction, Color color, bool rightHand)
            {
                NoteIndex = index; Note = note; Judgement = judgement; SongSeconds = seconds;
                Position = position; PlaneRotation = planeRotation; Direction = direction.normalized;
                Normal = planeRotation * Vector3.forward; Color = color; RightHand = rightHand;
            }
        }

        public readonly struct BurstInfo
        {
            public readonly bool Active;
            public readonly Request Request;
            public readonly int Count, FirstWaveCount, TotalCount;
            public readonly float SecondWaveDelay;
            public BurstInfo(bool active, Request request, int count, int firstWaveCount, int totalCount, float secondWaveDelay)
            { Active = active; Request = request; Count = count; FirstWaveCount = firstWaveCount; TotalCount = totalCount; SecondWaveDelay = secondWaveDelay; }
        }

        struct Seed
        {
            public Vector3 Offset, Velocity, Size;
            public Color Color;
            public float Delay, Lifetime;
        }

        sealed class Slot
        {
            public ParticleSystem System;
            public ParticleSystemRenderer Renderer;
            public bool IceShards;
            public readonly Seed[] Seeds = new Seed[ParticlesPerSlot];
            public readonly ParticleSystem.Particle[] Particles = new ParticleSystem.Particle[ParticlesPerSlot];
            public Request Request;
            public bool Active;
            public int Count, LiveCount, FirstWaveCount;
            public float SecondWaveDelay;
            public long Sequence;
        }

        struct Impulse { public float Amplitude, Duration; public int? MovingHead; }
        const byte HeadResolved = 1, HeadSuccess = 2, HoldResolved = 4;
        readonly Beatmap map;
        readonly float reach, stride;
        readonly Transform stageRoot;
        readonly Color tapColor, flickColor;
        readonly IRhythmHapticOutput haptics;
        readonly byte[] events;
        readonly Slot[] slots = new Slot[PoolCapacity];
        readonly Impulse[] pending = new Impulse[2];
        readonly double[] nextHoldPulse = new double[2];
        readonly List<Request> pendingHolds = new List<Request>(2);
        // Separate deadlines let one Hold end without silencing another on the same controller.
        readonly double[] strikeUntil;
        bool hasStrikes;
        readonly double[] playingUntil = new double[2];
        readonly int?[] playingHead = new int?[2];
        readonly GameObject root;
        readonly Settings settings;
        double lastSeconds = double.NegativeInfinity;
        long sequence;
        bool disposed;

        public int ActiveBursts { get; private set; }
        public int ActiveParticles { get; private set; }
        public int PeakBursts { get; private set; }
        public int PeakParticles { get; private set; }
        public int HeadBursts { get; private set; }
        public int CompletionBursts { get; private set; }
        public int RecycledBursts { get; private set; }
        public int DuplicateEvents { get; private set; }
        public int HapticEvents { get; private set; }
        public int HapticRequests { get; private set; }
        public int HapticAccepted { get; private set; }
        public int HapticRejected => HapticRequests - HapticAccepted;
        public int LeftRequests { get; private set; }
        public int RightRequests { get; private set; }
        public double SongSeconds => lastSeconds;

        public RhythmHitFeedback(Beatmap map, float reach, Transform stageRoot, Transform owner,
            Material material, Color tapColor, Color flickColor, Settings settings, IRhythmHapticOutput haptics,
            float? stride = null, bool stageLocal = false, bool iceShards = false)
        {
            if (material == null) throw new ArgumentNullException(nameof(material), "Assign the persistent hit-particle material.");
            this.map = map; this.reach = reach; this.stride = stride ?? reach;
            // In spectator mode the playfield moves. Emit directly in its coordinate
            // space so the burst stays on the note through a turn.
            this.stageRoot = stageLocal ? null : stageRoot;
            this.tapColor = tapColor; this.flickColor = flickColor;
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings)); this.haptics = haptics;
            events = new byte[map.Notes.Length];
            strikeUntil = new double[map.Notes.Length * 2];
            root = new GameObject("Freeman Hit Feedback (Runtime)");
            root.transform.SetParent(stageLocal ? stageRoot : owner, false);
            for (int i = 0; i < slots.Length; i++)
            {
                var obj = new GameObject("Hit burst " + i);
                obj.transform.SetParent(root.transform, false);
                var system = obj.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = system.main;
                main.playOnAwake = false; main.loop = false; main.maxParticles = ParticlesPerSlot;
                main.simulationSpace = stageLocal ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Shape;
                main.startSize3D = true; main.startRotation3D = false;
                main.gravityModifier = 0; main.startSpeed = 0;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                var emission = system.emission; emission.enabled = false;
                var shape = system.shape; shape.enabled = false;
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                // Camera-facing sprites retain their silhouette while trajectories stay in world space.
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.alignment = ParticleSystemRenderSpace.View;
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.sortMode = ParticleSystemSortMode.Distance;
                // Preallocate native storage as well as managed buffers before the song starts.
                var slot = slots[i] = new Slot { System = system, Renderer = renderer, IceShards = iceShards };
                for (int p = 0; p < ParticlesPerSlot; p++)
                    slot.Particles[p] = new ParticleSystem.Particle { startLifetime = 1, remainingLifetime = 1, startSize = .001f };
                system.Play(false); system.Pause(false);
                system.SetParticles(slot.Particles, ParticlesPerSlot);
                system.Clear(false); renderer.enabled = false;
            }
        }

        public static Request BuildRequest(Beatmap map, int index, Judgement judgement, double seconds,
            float reach, Transform stageRoot, Color tapColor, Color flickColor, float? stride = null, bool? rightHand = null,
            double? completionBeat = null)
        {
            var note = map.Notes[index]; bool complete = judgement == Judgement.HoldComplete;
            double beat = complete ? completionBeat ?? note.EndBeat : note.Beat;
            float yaw = complete && note.Hold.Length > 1 ? note.Hold[note.Hold.Length - 1].Yaw : note.Yaw;
            float pitch = complete && note.Hold.Length > 1 ? note.Hold[note.Hold.Length - 1].Pitch : note.Pitch;
            var rotation = stageRoot ? stageRoot.rotation : Quaternion.identity;
            var plane = rotation * Quaternion.Euler(pitch, (float)map.TrailAt(beat).Heading + yaw, 0);
            var position = map.WorldPosition(note, beat, reach, stride);
            return new Request(index, note, judgement, seconds, stageRoot ? stageRoot.TransformPoint(position) : position,
                plane, rotation * map.WorldSwingDirection(note), note.Swing.HasValue ? flickColor : tapColor, rightHand ?? note.RightHand);
        }

        // Called before Judge.Step; also safe for a direct event during controlled inspection.
        public void Advance(double seconds)
        {
            if (disposed || seconds == lastSeconds) return;
            if (seconds < lastSeconds) ClearEffects();
            lastSeconds = seconds;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Active) UpdateSlot(slots[i], seconds);
            UpdateCounts();
        }

        public bool OnJudged(int index, Judgement judgement, double seconds, bool? rightHand = null,
            double? completionBeat = null, bool gold = false)
        {
            if (disposed || index < 0 || index >= events.Length) return false;
            bool head = judgement == Judgement.HoldStart || judgement == Judgement.Perfect || judgement == Judgement.Good || judgement == Judgement.Miss;
            bool complete = judgement == Judgement.HoldComplete;
            if ((head && (events[index] & HeadResolved) != 0) || (!head && (events[index] & HoldResolved) != 0))
            { DuplicateEvents++; return false; }
            if (head) events[index] |= HeadResolved;
            else if (complete || judgement == Judgement.HoldBreak) events[index] |= HoldResolved;
            if (judgement == Judgement.Miss || judgement == Judgement.HoldBreak) return false;
            if (complete && ((events[index] & HeadSuccess) == 0 || map.Notes[index].Hold.Length < 2)) return false;
            if (!head && !complete) return false;
            if (head) events[index] |= HeadSuccess;
            Advance(seconds); // Old particles first; new particles begin at age zero exactly once.
            var request = BuildRequest(map, index, judgement, seconds, reach, stageRoot,
                gold ? IceNoteSkin.Gold : tapColor, gold ? IceNoteSkin.Gold : flickColor, stride, rightHand, completionBeat);
            if (judgement == Judgement.HoldStart || complete) pendingHolds.Add(request);
            else QueueHaptic(request);
            if (settings.particlesEnabled) Spawn(request, gold);
            return true;
        }

        void QueueHaptic(Request request, bool moving = false)
        {
            if (!settings.hapticsEnabled) return;
            float amplitude = request.Complete ? settings.holdCompleteAmplitude : request.Note.Swing.HasValue ? settings.flickAmplitude : settings.tapAmplitude;
            float duration = request.Complete ? settings.holdCompleteDuration : request.Note.Swing.HasValue ? settings.flickDuration : settings.tapDuration;
            amplitude = settings.Amplitude(amplitude, request.Judgement == Judgement.Good);
            duration = Mathf.Clamp(duration, 0, .05f);
            if (amplitude <= 0 || duration <= 0) return;
            int hand = request.RightHand ? 1 : 0;
            // An independent note on this hand must survive a simultaneous Hold completion.
            if (pending[hand].Amplitude == 0 && moving) pending[hand].MovingHead = request.NoteIndex;
            if (!moving) pending[hand].MovingHead = null;
            pending[hand].Amplitude = Mathf.Max(pending[hand].Amplitude, amplitude);
            pending[hand].Duration = Mathf.Max(pending[hand].Duration, duration);
            HapticEvents++;
        }

        internal void FlushHaptics(double now, RhythmJudge judge) =>
            FlushHaptics(now, judge.LeftOnHold, judge.RightOnHold, judge);

        public void FlushHaptics(double realtimeSeconds = 0, bool leftOnHold = false, bool rightOnHold = false) =>
            FlushHaptics(realtimeSeconds, leftOnHold, rightOnHold, null);

        // Once after all judgements, so a final strike cannot start another pulse.
        void FlushHaptics(double realtimeSeconds, bool leftOnHold, bool rightOnHold, RhythmJudge judge)
        {
            if (disposed) return;
            if (!settings.hapticsEnabled || settings.masterStrength <= 0)
            {
                ClearPendingHaptics();
                return;
            }
            foreach (var request in pendingHolds)
            {
                bool moving = judge?.Path(request.NoteIndex)?.Flicks != null;
                if (moving && (request.Complete || judge.States[request.NoteIndex] != NoteState.Holding)) continue;
                QueueHaptic(request, moving);
            }
            pendingHolds.Clear();

            float holdAmplitude = settings.Amplitude(settings.holdSustainAmplitude, false);
            for (int hand = 0; hand < 2; hand++)
            {
                bool right = hand == 1;
                double until = 0;
                if (judge != null && holdAmplitude > 0)
                    foreach (int index in judge.MovingHolds)
                    {
                        var chain = judge.Path(index).Flicks;
                        int slot = index * 2 + hand;
                        if (right ? chain.RightStruck : chain.LeftStruck)
                        {
                            strikeUntil[slot] = realtimeSeconds + StrikeDuration;
                            hasStrikes = true;
                        }
                        until = Math.Max(until, strikeUntil[slot]);
                    }

                var impulse = pending[hand];
                pending[hand] = default;
                bool movingPulse = false;
                if (playingUntil[hand] <= realtimeSeconds) playingUntil[hand] = 0;
                if (nextHoldPulse[hand] <= realtimeSeconds) playingHead[hand] = null;
                bool headEnded = playingHead[hand] is int head && judge?.States[head] != NoteState.Holding;
                if (headEnded || (playingUntil[hand] > realtimeSeconds && until <= realtimeSeconds))
                {
                    haptics?.Stop(right);
                    playingUntil[hand] = nextHoldPulse[hand] = 0;
                    playingHead[hand] = null;
                }
                if (impulse.Amplitude > 0)
                {
                    // Short note impulses have priority. Resume any remaining strike time afterwards.
                    nextHoldPulse[hand] = realtimeSeconds + impulse.Duration;
                }
                else if (until > realtimeSeconds)
                {
                    if (realtimeSeconds < nextHoldPulse[hand] || playingUntil[hand] == until) continue;
                    impulse = new Impulse { Amplitude = holdAmplitude, Duration = (float)(until - realtimeSeconds) };
                    movingPulse = true;
                }
                else if ((right ? rightOnHold : leftOnHold) && holdAmplitude > 0 && realtimeSeconds >= nextHoldPulse[hand])
                {
                    impulse = new Impulse { Amplitude = holdAmplitude, Duration = HoldPulseDuration };
                    nextHoldPulse[hand] = realtimeSeconds + HoldPulseInterval;
                }
                else continue;
                HapticRequests++;
                if (right) RightRequests++; else LeftRequests++;
                if (haptics != null && haptics.Send(right, impulse.Amplitude, impulse.Duration))
                {
                    HapticAccepted++;
                    playingUntil[hand] = movingPulse ? until : 0;
                    playingHead[hand] = impulse.MovingHead;
                }
            }
        }

        void Spawn(Request request, bool gold)
        {
            Slot slot = null;
            for (int i = 0; i < slots.Length; i++)
                if (!slots[i].Active) { slot = slots[i]; break; }
            if (slot == null)
            {
                slot = slots[0];
                for (int i = 1; i < slots.Length; i++) if (slots[i].Sequence < slot.Sequence) slot = slots[i];
                RecycledBursts++;
            }
            slot.Request = request; slot.Active = true; slot.Sequence = ++sequence;
            bool flick = request.Note.Swing.HasValue && !request.Complete;
            uint random = (uint)(request.NoteIndex + 1) * 747796405u + (request.Complete ? 2891336453u : 17u);
            int firstWaveCount = request.Complete ? 2 : 4 + (int)(Next(ref random) * 3);
            int secondWaveCount = request.Complete ? 1 : 4 + (int)(Next(ref random) * 3);
            // Pure uses nine fragments per head (round(26/3) in the preview).
            // Keep the song-clock stagger and the lighter three-particle hold release.
            if (slot.IceShards && !request.Complete) { firstWaveCount = 5; secondWaveCount = 4; }
            float secondWaveDelay = Mathf.Lerp(.0275f,.0425f,Next(ref random));
            slot.Count = firstWaveCount + secondWaveCount;
            slot.FirstWaveCount = firstWaveCount; slot.SecondWaveDelay = secondWaveDelay;
            for (int i = 0; i < slot.Count; i++)
            {
                // Independent polar samples avoid the old evenly spaced six-point ring.
                float radialAngle = Next(ref random) * 360;
                Vector3 radial = request.PlaneRotation * (Quaternion.AngleAxis(radialAngle, Vector3.forward) * Vector3.up);
                float angle = Mathf.Lerp(-30, 30, Next(ref random));
                Vector3 direction = flick ? Quaternion.AngleAxis(angle, request.Normal) * request.Direction
                    : Quaternion.AngleAxis(Mathf.Lerp(-25,25,Next(ref random)),request.Normal) * radial;
                float radius = request.Complete ? Mathf.Lerp(.01f,.025f,Next(ref random)) : Mathf.Lerp(.025f,.05f,Next(ref random));
                if (flick)
                {
                    var along = request.Direction * Vector3.Dot(radial, request.Direction);
                    radial = FlickAlong * along + FlickAcross * (radial - along);
                }
                float diameter = (request.Complete ? .018f : Mathf.Lerp(.026f,.044f,Next(ref random))) * .7f;
                // Vary the gold without advancing the random stream used by shard motion.
                var color = gold ? Color.Lerp(request.Color, IceNoteSkin.Champagne, (i * 5 % 9) / 8f)
                    : request.Complete || i % 3 != 2 ? Color.white : request.Color;
                color.a = request.Judgement == Judgement.Good ? .75f : 1;
                slot.Seeds[i] = new Seed
                {
                    Offset = radial * radius,
                    // Spread 20% faster. Tap also retreats along the fixed note normal, away from the player.
                    Velocity = direction * (request.Complete ? Mathf.Lerp(.12f,.24f,Next(ref random)) : Mathf.Lerp(.32f,.56f,Next(ref random)))
                        + (!flick && !request.Complete ? request.Normal * .9f : Vector3.zero),
                    Size = new Vector3(diameter,diameter,diameter),
                    Color = color,
                    Delay = i < firstWaveCount ? 0 : secondWaveDelay,
                    Lifetime = request.Complete ? Mathf.Lerp(.135f,.18f,Next(ref random)) : Mathf.Lerp(.18f,.27f,Next(ref random))
                };
            }
            // Includes initial offset, radial spread, tap recoil and the full billboard radius.
            slot.Renderer.bounds = new Bounds(request.Position, Vector3.one * .9f);
            if (request.Complete) CompletionBursts++; else HeadBursts++;
            UpdateSlot(slot, request.SongSeconds); UpdateCounts();
        }

        static float Next(ref uint state)
        { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return (state & 0x00ffffff) / 16777216f; }

        static void UpdateSlot(Slot slot, double seconds)
        {
            float age = Mathf.Max(0, (float)(seconds - slot.Request.SongSeconds));
            int live = 0; bool pending = false;
            for (int i = 0; i < slot.Count; i++)
            {
                var seed = slot.Seeds[i];
                float particleAge = age - seed.Delay;
                if (particleAge < 0) { pending = true; continue; }
                if (particleAge >= seed.Lifetime) continue;
                float remaining = 1 - particleAge / seed.Lifetime;
                // Rotate shards on the same clock as the fade so pausing also freezes the facets.
                // Gentle shrink avoids turning the late frames into pinprick-sized debris.
                Color color = seed.Color; color.a *= remaining * remaining * (3 - 2 * remaining);
                slot.Particles[live++] = new ParticleSystem.Particle
                {
                    position = slot.Request.Position + seed.Offset + seed.Velocity * particleAge,
                    // No native clock simulation: sizes, alpha and position all use song time.
                    velocity = seed.Velocity, startLifetime = seed.Lifetime, remainingLifetime = seed.Lifetime - particleAge,
                    startSize3D = seed.Size * (.6f + .4f * remaining), startColor = color,
                    rotation = slot.IceShards ? i * 137.5f + particleAge * 160 : 0,
                    randomSeed = (uint)i + 1
                };
            }
            slot.System.SetParticles(slot.Particles, live);
            slot.LiveCount = live; slot.Active = live > 0 || pending; slot.Renderer.enabled = live > 0;
        }

        void UpdateCounts()
        {
            ActiveBursts = ActiveParticles = 0;
            for (int i = 0; i < slots.Length; i++) if (slots[i].Active)
            { ActiveBursts++; ActiveParticles += slots[i].LiveCount; }
            PeakBursts = Mathf.Max(PeakBursts, ActiveBursts); PeakParticles = Mathf.Max(PeakParticles, ActiveParticles);
        }

        public BurstInfo GetBurstInfo(int slotIndex)
        { var slot = slots[slotIndex]; return new BurstInfo(slot.Active, slot.Request, slot.LiveCount, slot.FirstWaveCount, slot.Count, slot.SecondWaveDelay); }
        public int CopyParticles(int slotIndex, ParticleSystem.Particle[] buffer) => slots[slotIndex].System.GetParticles(buffer);
        // Diagnostics use the persistent seed identity, including after expired particles are compacted.
        public Vector3 GetSpawnOffset(int slotIndex, uint particleSeed) => slots[slotIndex].Seeds[(int)particleSeed - 1].Offset;
        public float GetSpawnDelay(int slotIndex, uint particleSeed) => slots[slotIndex].Seeds[(int)particleSeed - 1].Delay;
        public void ClearPendingHaptics()
        {
            pendingHolds.Clear();
            for (int hand = 0; hand < 2; hand++)
            {
                if (playingUntil[hand] > 0 || playingHead[hand].HasValue) haptics?.Stop(hand == 1);
                pending[hand] = default;
                playingHead[hand] = null;
                playingUntil[hand] = nextHoldPulse[hand] = 0;
            }
            if (hasStrikes) Array.Clear(strikeUntil, 0, strikeUntil.Length);
            hasStrikes = false;
        }

        public void ClearEffects()
        {
            ClearPendingHaptics();
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i]; slot.System.Clear(false); slot.Renderer.enabled = false;
                slot.Active = false; slot.LiveCount = 0;
            }
            ActiveBursts = ActiveParticles = 0;
        }

        public void ResetSession()
        {
            ClearEffects(); Array.Clear(events, 0, events.Length);
            lastSeconds = double.NegativeInfinity; sequence = 0;
            PeakBursts = PeakParticles = HeadBursts = CompletionBursts = RecycledBursts = DuplicateEvents = 0;
            HapticEvents = HapticRequests = HapticAccepted = LeftRequests = RightRequests = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            ClearEffects(); disposed = true;
            if (Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
