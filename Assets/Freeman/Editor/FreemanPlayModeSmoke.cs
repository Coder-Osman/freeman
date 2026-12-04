using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Freeman.Editor
{
    // Editor-only integration probe. Sends real Input System events through XRI's simulated
    // devices and TrackedPoseDrivers; it never sets controller transforms or judge scores.
    public static class FreemanPlayModeSmoke
    {
        static RhythmGame game;
        static XRInteractionSimulator simulator;
        static XRSimulatedController left, right;
        static double pauseUntil, frozenAtPause, maxClockError, sumClockError, deadline;
        static int phase, clockSamples;
        static bool screenshotTaken;
        static bool simulatorWasEnabled;
        public static string LastResult { get; private set; } = "Not run";

        [MenuItem("Freeman/Run Play Mode Smoke Test")]
        public static void Begin()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            Cleanup();
            game = UnityEngine.Object.FindFirstObjectByType<RhythmGame>();
            simulator = UnityEngine.Object.FindFirstObjectByType<XRInteractionSimulator>();
            if (game == null || simulator == null) throw new InvalidOperationException("Game and XRI simulator are required.");
            if (game.Map.Notes.Length != 27 || game.Map.EndBeat != 17)
                throw new InvalidOperationException("This legacy probe only supports standard. Use Record PC Gameplay for spatial ovo.");
            left = InputSystem.devices.OfType<XRSimulatedController>().Single(d => d.usages.Contains(UnityEngine.InputSystem.CommonUsages.LeftHand));
            right = InputSystem.devices.OfType<XRSimulatedController>().Single(d => d.usages.Contains(UnityEngine.InputSystem.CommonUsages.RightHand));
            simulatorWasEnabled = simulator.enabled;
            simulator.enabled = false; // Keep the lifecycle manager and its simulated devices alive.
            phase = 0; clockSamples = 0; maxClockError = sumClockError = 0; screenshotTaken = false;
            LastResult = "Running"; deadline = EditorApplication.timeSinceStartup + 30;
            Directory.CreateDirectory("Logs/Freeman");
            game.StartSong();
            if (game.State != SessionState.Playing) { Cleanup(); throw new InvalidOperationException("Song did not start: " + game.Feedback); }
            // Exercise the pre-scheduled countdown pause path first.
            game.TogglePause(); frozenAtPause = game.SongSeconds;
            pauseUntil = EditorApplication.timeSinceStartup + .25;
            InputSystem.onBeforeUpdate += Inject;
            EditorApplication.update += Monitor;
        }

        static void Inject()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic || game == null) return;
            var field = game.transform.Find("Freeman Playfield (Runtime)");
            if (field == null) return;
            for (int h = 0; h < 2; h++)
            {
                bool isRight = h == 1;
                Vector3 target = new Vector3(isRight ? .35f : -.35f, -.2f, .35f);
                bool press = false;
                double beat = game.Beat, seconds = game.SongSeconds;
                int chosen = -1;
                for (int i = 0; i < game.Map.Notes.Length; i++)
                {
                    var n = game.Map.Notes[i];
                    if (n.RightHand == isRight && game.Judge.States[i] == NoteState.Holding && beat < n.EndBeat)
                    { chosen = i; break; }
                }
                if (chosen < 0)
                {
                    for (int i = 0; i < game.Map.Notes.Length; i++)
                    {
                        var n = game.Map.Notes[i]; double dt = seconds - game.Map.BeatToSeconds(n.Beat);
                        if (n.RightHand == isRight && game.Judge.States[i] == NoteState.Pending && dt >= 0 && dt < .08)
                        { chosen = i; press = i % 2 == 0; break; }
                    }
                }
                if (chosen >= 0) target = game.Map.WorldPosition(game.Map.Notes[chosen], beat, game.reach);
                var controller = isRight ? game.rightController : game.leftController;
                Vector3 grip = field.TransformPoint(target) - controller.parent.TransformDirection(Vector3.forward * .08f);
                var state = new XRSimulatedControllerState
                {
                    isTracked = true, trackingState = 3, devicePosition = controller.parent.InverseTransformPoint(grip),
                    deviceRotation = Quaternion.identity, trigger = press ? 1 : 0
                };
                state = state.WithButton(ControllerButton.TriggerButton, press);
                InputSystem.QueueStateEvent(isRight ? right : left, state);
            }
        }

        static void Monitor()
        {
            if (!EditorApplication.isPlaying || game == null) { Fail("Play Mode ended before completion."); return; }
            if (EditorApplication.timeSinceStartup > deadline) { Fail("Timed out."); return; }
            if (phase == 0 || phase == 2)
            {
                if (Math.Abs(game.SongSeconds - frozenAtPause) > 1e-9) { Fail("Song clock advanced while paused."); return; }
                if (EditorApplication.timeSinceStartup >= pauseUntil)
                { game.TogglePause(); phase++; }
                return;
            }
            if (phase == 1 && game.SongSeconds > 1.35)
            {
                game.TogglePause(); frozenAtPause = game.SongSeconds;
                pauseUntil = EditorApplication.timeSinceStartup + .35; phase = 2; return;
            }
            if (game.State == SessionState.Playing && game.SongSeconds > .1)
            {
                double error = Math.Abs(game.AudioClockError);
                maxClockError = Math.Max(maxClockError, error); sumClockError += error; clockSamples++;
                if (!screenshotTaken && game.Beat > 5)
                { ScreenCapture.CaptureScreenshot("Logs/Freeman/gameplay.png"); screenshotTaken = true; }
            }
            if (game.State != SessionState.Finished) return;
            var j = game.Judge;
            bool pass = j.Perfect == 27 && j.Good == 0 && j.Misses == 0 && j.HoldsCompleted == 8 && j.HoldsBroken == 0
                && j.Score == 31000 && phase == 3 && clockSamples > 0 && maxClockError < .08;
            LastResult = (pass ? "PASS" : "FAIL") + $" notes={j.Perfect + j.Good}/27 perfect={j.Perfect} good={j.Good} miss={j.Misses} holds={j.HoldsCompleted}/8 broken={j.HoldsBroken} score={j.Score} maxCombo={j.MaxCombo} pausePhases={phase} audioSamples={clockSamples} maxClockErrorMs={maxClockError * 1000:F3} meanClockErrorMs={(clockSamples > 0 ? sumClockError / clockSamples * 1000 : 0):F3}";
            File.WriteAllText("Logs/Freeman/playmode-smoke.txt", LastResult);
            ScreenCapture.CaptureScreenshot("Logs/Freeman/results.png");
            Debug.Log("FREEMAN SMOKE " + LastResult);
            Cleanup();
        }

        static void Fail(string error)
        {
            LastResult = "FAIL " + error;
            Directory.CreateDirectory("Logs/Freeman"); File.WriteAllText("Logs/Freeman/playmode-smoke.txt", LastResult);
            Debug.LogError(LastResult); Cleanup();
        }

        static void Cleanup()
        {
            InputSystem.onBeforeUpdate -= Inject;
            EditorApplication.update -= Monitor;
            if (simulator != null) simulator.enabled = simulatorWasEnabled;
            simulator = null; game = null; left = right = null;
        }
    }
}
