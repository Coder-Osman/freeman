using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Freeman.Tests
{
    public class ChapterTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static Transform Root(RhythmGame game) => game.transform.Find("Freeman Room (Runtime)");

        static void Advance(RhythmRoom room, double elapsed)
        {
            typeof(RhythmRoom).GetField("launchStart", Private).SetValue(room, Time.unscaledTimeAsDouble - elapsed);
            room.Update(false, false, false, default);
        }

        static void StandIn(RhythmGame game, string chapter)
        {
            var hall = Root(game).Find("Selection hall");
            var mark = hall.Find(chapter + " position beacon");
            var poster = hall.Find(chapter + " poster");
            Assert.True(mark.gameObject.activeInHierarchy);
            game.head.position = mark.position + Vector3.up * (game.head.position.y - mark.position.y);
            game.head.LookAt(poster);
        }

        // Drive the same two positions as a player approaching and crossing the sill.
        internal static void WalkOut(RhythmGame game, RhythmRoom room)
        {
            var door = Root(game).Find("Selection hall/Return to menu");
            Assert.IsTrue(door.gameObject.activeInHierarchy);
            var eye = door.position + Vector3.up * (game.head.position.y - door.position.y);
            foreach (float depth in new[] { 1.6f, .55f })
            {
                game.head.position = eye - door.forward * depth;
                room.Update(false, false, false, default);
            }
        }

        internal static void Enter(RhythmGame game, RhythmRoom room, string chapter = "正式谱")
        {
            StandIn(game, chapter);
            room.Update(false, false, false, default);
            Assert.IsTrue(Root(game).Find("Selection hall/" + chapter + " track list").gameObject.activeInHierarchy);
            Assert.IsFalse(Root(game).Find("Song posters").gameObject.activeInHierarchy);
            room.Update(true, false, false, default);
            Assert.IsTrue(Root(game).Find("Song posters").gameObject.activeInHierarchy);
            Advance(room, 2);
            room.Update(false, false, false, default);
        }

        internal static RhythmRoom Calibrate(RhythmGame game, float size, float yaw, float? width = null)
        {
            var room = (RhythmRoom)typeof(RhythmGame).GetField("room", Private).GetValue(game);
            var head = game.head;
            void Confirm() => room.Update(true, false, false, default);
            head.SetPositionAndRotation(new Vector3(-2, 1.65f, 3), Quaternion.Euler(0, yaw, 0));
            room.Update(false, false, false, default);
            Confirm();
            RhythmRoomTests.SettleBackground(room);
            Confirm(); Confirm();
            head.position += head.forward * size;
            Confirm();
            head.position += head.right * (width ?? size);
            Confirm();
            var invitation = RhythmTutorial.InvitationPreference;
            int previous = PlayerPrefs.GetInt(invitation, -1);
            PlayerPrefs.SetInt(invitation, 1);
            try { Confirm(); RhythmRoomTests.ConfirmView(room); }
            finally
            {
                if (previous < 0) PlayerPrefs.DeleteKey(invitation);
                else PlayerPrefs.SetInt(invitation, previous);
            }
            RhythmRoomTests.SettleBackground(room);
            Assert.True(room.InLobby);
            return room;
        }

        [UnityTest]
        public IEnumerator ChapterRequiresPositionAndGazeThenLaunchesOnlyItsSongsFromTheFeet()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = Calibrate(game, 7, 32);
            var head = game.head;
            var root = Root(game);
            var hall = root.Find("Selection hall");
            var posters = root.Find("Song posters");
            var official = hall.Find("正式谱 poster");
            var test = hall.Find("测试谱 poster");
            var audio = root.GetComponent<AudioSource>();
            var door = hall.Find("Return to menu");
            var doorPosition = door.position;
            var destination = door.Find("Home/Destination").GetComponent<Text>();
            void Tick(bool a = false, bool b = false) => room.Update(a, b, false, default);
            Assert.IsFalse(posters.gameObject.activeSelf);
            Assert.IsNull(hall.Find("Tutorial poster"));
            Assert.AreEqual("4 首", official.Find("Count").GetComponent<Text>().text);
            Assert.AreEqual("2 首", test.Find("Count").GetComponent<Text>().text);
            Assert.AreEqual("返回主菜单", destination.text);
            Assert.False(room.ModeShortcut());
            Assert.IsTrue(room.InLobby);
            Assert.False(hall.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Y  ")));
            foreach (string chapter in new[] { "正式谱", "测试谱" })
            {
                var mark = hall.Find(chapter + " position beacon");
                Assert.True(mark.gameObject.activeInHierarchy);
                Assert.True(mark.GetComponentInChildren<MeshRenderer>().enabled);
            }
            head.LookAt(official);
            Tick(a: true);
            Assert.IsFalse(posters.gameObject.activeSelf, "Looking from outside cannot enter");
            StandIn(game, "正式谱");
            head.LookAt(test);
            Tick(a: true);
            Assert.IsFalse(posters.gameObject.activeSelf, "Looking at a different chapter cannot enter");
            head.LookAt(official);
            Tick(b: true);
            Tick();
            Assert.IsFalse(posters.gameObject.activeSelf, "Do not select through global settings");
            Tick(b: true);
            var list = hall.Find("正式谱 track list");
            head.position += official.right * .32f;
            head.LookAt(official);
            Tick(a: true);
            Assert.False(list.gameObject.activeInHierarchy, "The outer ring cannot start a new selection");
            Assert.False(posters.gameObject.activeSelf);
            StandIn(game, "正式谱");
            Tick();
            Assert.True(list.gameObject.activeInHierarchy);
            Assert.False(posters.gameObject.activeSelf, "Looking only opens the preview");
            head.position += official.right * .32f;
            head.LookAt(official);
            var foot = new Vector3(head.position.x, .035f, head.position.z);
            Tick(a: true);
            Assert.False(list.gameObject.activeInHierarchy);
            Assert.AreEqual(doorPosition, door.position);
            Assert.AreEqual("返回章节选择", destination.text);
            Assert.False(hall.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Y  ")));
            Assert.IsFalse(official.gameObject.activeInHierarchy);
            Assert.IsFalse(test.gameObject.activeInHierarchy);
            Assert.IsFalse(hall.Find("测试谱 position beacon").gameObject.activeInHierarchy);
            var members = posters.Cast<Transform>().Where(p => p.gameObject.activeInHierarchy).ToArray();
            CollectionAssert.AreEquivalent(new[] { "GEKKOU poster", "UMIYURI KAITEITAN poster", "MEINICHI poster", "TUTORIAL poster" },
                members.Select(p => p.name));
            foreach (var member in members)
                Assert.Less(Vector3.Distance(member.position, foot), .001f);
            head.position += official.right * .5f;
            Advance(room, .30);
            Vector3 mid = members[0].position;
            Assert.Greater(mid.y, .6f);
            Assert.IsNull(audio.clip);
            Tick(a: true);
            Assert.IsNull(game.Map);
            Advance(room, 1);
            Tick();
            Assert.Greater(members[0].position.y, 1);
            Assert.Greater(Vector3.Distance(mid, members[0].position), .1f);
            foreach (var member in members)
                Assert.Less(Vector3.Dot(foot - member.position, member.forward), 0, member.name);
            Assert.IsFalse(root.Find("MOUSOU position beacon").gameObject.activeSelf);
            Assert.IsTrue(root.Find("MEINICHI position beacon").gameObject.activeSelf);
            Assert.IsFalse(room.ModeShortcut());
            WalkOut(game, room);
            Assert.AreEqual("返回主菜单", destination.text);
            Assert.IsFalse(posters.gameObject.activeSelf);
            Enter(game, room, "测试谱");
            CollectionAssert.AreEquivalent(new[] { "WARNING WARNING WARNING poster", "MOUSOU poster" },
                posters.Cast<Transform>().Where(p => p.gameObject.activeInHierarchy).Select(p => p.name));
            Assert.IsFalse(root.Find("MEINICHI position beacon").gameObject.activeSelf);
            Assert.IsFalse(root.Find("TUTORIAL position beacon").gameObject.activeSelf);
            head.position = root.Find("MOUSOU position beacon").position + Vector3.up * 1.638f;
            head.LookAt(posters.Find("MOUSOU poster"));
            Tick();
            Assert.True(posters.Find("MOUSOU poster/Focus frame").gameObject.activeInHierarchy);
            Assert.IsFalse(room.ModeShortcut());
            WalkOut(game, room);
            Assert.IsNull(audio.clip);
            Assert.False(hall.Find("Performance settings").gameObject.activeInHierarchy);
            Assert.False(hall.Find("Score history").gameObject.activeInHierarchy);
            Assert.False(root.Find("MOUSOU position beacon").gameObject.activeSelf);
            Assert.True(official.gameObject.activeInHierarchy);
            Assert.IsFalse(room.ModeShortcut());
            WalkOut(game, room);
            Assert.True(room.MenuVisible);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ChapterPreviewUsesOnlyTheLeftBoardAndKeepsFocusUntilLeavingTheRing()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = Calibrate(game, 7, -27);
            var head = game.head;
            var root = Root(game);
            var hall = root.Find("Selection hall");
            var posters = root.Find("Song posters");
            void Tick(bool a = false, bool b = false) => room.Update(a, b, false, default);
            foreach (string chapter in new[] { "正式谱", "测试谱" })
            {
                var card = hall.Find(chapter + " poster");
                var other = hall.Find((chapter == "正式谱" ? "测试谱" : "正式谱") + " poster");
                var list = hall.Find(chapter + " track list");
                StandIn(game, chapter);
                Vector3 at = head.position;
                Tick();
                Assert.IsFalse(other.gameObject.activeSelf);
                Assert.IsTrue(card.Find("Action").gameObject.activeInHierarchy);
                Assert.That(list.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0));
                typeof(RhythmRoom).GetField("openedAt", Private).SetValue(room, Time.unscaledTimeAsDouble - 1);
                Tick();
                Assert.That(list.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
                Assert.Greater(Vector3.Dot(list.forward, -card.right), .999f);
                Assert.That(Vector3.Dot(list.position - at, card.right), Is.EqualTo(-.73f).Within(.001f));
                Assert.That(list.position.y, Is.EqualTo(card.position.y).Within(.001f));
                Assert.False(hall.Find("Score history").gameObject.activeInHierarchy);
                Assert.False(hall.Find("Performance settings").gameObject.activeInHierarchy);
                var songs = chapter == "正式谱"
                    ? new[] { "GEKKOU", "UMIYURI KAITEITAN", "MEINICHI", "TUTORIAL" }
                    : new[] { "WARNING WARNING WARNING", "MOUSOU" };
                Assert.AreEqual(songs.Length, list.GetComponentsInChildren<RawImage>().Length);
                for (int i = 0; i < songs.Length; i++)
                {
                    var song = posters.Find(songs[i] + " poster");
                    foreach (var label in new[] { "Song", "Artist", "Tempo" })
                        Assert.AreEqual(song.Find(label).GetComponent<Text>().text, list.Find(label + " " + i).GetComponent<Text>().text);
                    Assert.AreSame(song.Find("Cover").GetComponent<RawImage>().texture,
                        list.Find("Cover " + i).GetComponent<RawImage>().texture);
                }
                CollectionAssert.AreEquivalent(chapter == "正式谱"
                    ? new[] { "FREEDOM 13+", "CONSTRAINT 6", "FREEDOM 13", "LIBERITY 14", "入门 4" }
                    : new[] { "VER4", "FREEDOM" },
                    list.GetComponentsInChildren<Text>().Where(t => t.name.StartsWith("Level ")).Select(t => t.text));
                head.position = at + card.right * .45f;
                head.LookAt(list);
                Tick(a: true);
                Tick(b: true);
                Assert.True(list.gameObject.activeInHierarchy);
                Assert.False(card.Find("Action").gameObject.activeInHierarchy);
                Assert.False(hall.Find("Performance settings").gameObject.activeInHierarchy);
                Assert.False(posters.gameObject.activeInHierarchy);
                Assert.IsNull(root.GetComponent<AudioSource>().clip);
                head.position = at + card.right * .51f;
                Tick();
                Assert.False(list.gameObject.activeInHierarchy);
                Assert.True(other.gameObject.activeSelf);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ReverseFacingChartStartsInTheDirectionOfItsPosterAndKeepsTheBoundary()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = Calibrate(game, 14, 37);
            Enter(game, room);
            var area = (RhythmRoomArea)typeof(RhythmRoom).GetField("area", Private).GetValue(room);
            var turned = area.Opposite();
            foreach (var point in new[] { area.Area.min, area.Area.max, area.Area.center,
                new Vector2(area.Area.xMin, area.Area.yMax) })
            {
                Assert.That(Vector3.Distance(turned.ToWorld(-point), area.ToWorld(point)), Is.LessThan(.0001f));
                Assert.AreEqual(area.ContainsLocal(point), turned.ContainsLocal(-point));
            }
            var root = Root(game);
            var poster = root.Find("Song posters/UMIYURI KAITEITAN poster");
            var anchor = root.Find("UMIYURI KAITEITAN position beacon").position;
            game.head.SetPositionAndRotation(anchor + Vector3.up * 1.638f, poster.rotation);
            room.Update(false, false, false, default);
            Assert.True(room.Update(true, false, false, default));
            var stage = game.transform.Find("Freeman Playfield (Runtime)");
            var start = stage.TransformPoint(game.Map.TrailPosition(game.Map.StartBeat, game.Judge.Stride));
            Assert.Less(RhythmRoomArea.Horizontal(start - anchor).magnitude, .0001f);
            var heading = (float)game.Map.TrailAt(game.Map.StartBeat).Heading;
            var direction = stage.rotation * Quaternion.Euler(0, heading, 0) * Vector3.forward;
            Assert.Greater(Vector3.Dot(direction, poster.forward), .9999f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator TightRoomKeepsSeparateRingsWhenLegalStartsAreLessThanAMetreApart()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var settings = typeof(RhythmGame).GetField("room", Private).GetValue(game);
            typeof(RhythmRoom).GetField("stepValue", Private).SetValue(settings, 8);
            typeof(RhythmRoom).GetField("reachStep", Private).SetValue(settings, 14);
            var room = Calibrate(game, 2, 16, 2.25f);
            Enter(game, room);
            var root = Root(game);
            var left = root.Find("GEKKOU position beacon");
            var right = root.Find("MEINICHI position beacon");
            float separation = Vector3.Distance(left.position, right.position);
            Assert.Less(separation, 1);
            float Radius(Transform beacon) => RhythmRoomArea.StartRadius * beacon.lossyScale.x;
            Assert.Less(Radius(left) + Radius(right), separation);
            Assert.Greater(Radius(left), RhythmRoomArea.CenterEntryRadius);
            var poster = root.Find("Song posters/GEKKOU poster");
            game.head.SetPositionAndRotation(left.position + Vector3.up * 1.638f, poster.rotation);
            room.Update(false, false, false, default);
            Assert.True(poster.Find("Focus frame").gameObject.activeInHierarchy);
            game.head.position += poster.right * (Radius(left) + .02f);
            room.Update(false, false, false, default);
            Assert.IsFalse(poster.Find("Focus frame").gameObject.activeInHierarchy);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AbortingLaunchRequiresConfirmationAgainAndDoesNotMoveTheLandingSites()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var game = RhythmRoomTests.CreateRoomGame();
            var room = Calibrate(game, 2, -41);
            var root = Root(game);
            var poster = root.Find("Song posters/GEKKOU poster");
            var landing = poster.position;
            StandIn(game, "正式谱");
            room.Update(true, false, false, default);
            Advance(room, .25);
            Assert.AreNotEqual(landing, poster.position);
            Assert.False(room.ModeShortcut());
            WalkOut(game, room);
            room.Update(false, false, false, default);
            Assert.False(poster.gameObject.activeInHierarchy);
            game.head.Rotate(0, 150, 0);
            room.Update(false, false, false, default);
            Enter(game, room);
            Assert.That(Vector3.Distance(poster.position, landing), Is.LessThan(.0001f));
            Assert.False(room.ModeShortcut());
            WalkOut(game, room);
            room.Update(false, false, true, default);
            Assert.False(room.InLobby);
            Assert.False(root.Find("Selection hall").gameObject.activeSelf);
            yield return new ExitPlayMode();
        }
    }
}
