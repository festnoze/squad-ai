// PlayMode check of the UI mouse cursor (contract 15.10) on the real UI built by GameDirector: a simulated pointer
// (UiCursor.TestPointerPosition / TestPointerHeld, read by UiCursorDriver instead of the mouse) is placed over JOUER (hand),
// the Europe map (open hand, closed while held, kept while the drag leaves the map), the country screen's Back button
// (hand), its hidden reset tap target (arrow), the simulated ad overlay (hand on its button, arrow on its backdrop), and in a
// round over the HUD pause button (hand) and the field (arrow). Destroying the UI gives the system arrow back.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace PainterIO.Tests
{
    public sealed class UiCursorPlayTests
    {
        private const string TestKey = "pio.europe.progress.cursor-test";

        [UnityTest]
        public IEnumerator Cursor_FollowsTheMenusTheMapTheAdAndTheHud()
        {
            if (GameDirector.Instance != null)
            {
                Object.Destroy(GameDirector.Instance.gameObject);
                yield return null;
            }
            string previousKey = EuropeProgress.StorageKey;
            string previousSkillsKey = SkillProgress.StorageKey;
            bool previousMemoryOnly = SaveData.MemoryOnly;
            EuropeProgress.StorageKey = TestKey;
            EuropeProgress.ResetProgress();
            SkillProgress.StorageKey = TestKey + ".skills";
            SaveData.MemoryOnly = true;
            UiCursor.EnabledOverride = true;
            UiCursor.TestPointerPosition = new Vector2(-5000f, -5000f);   // off screen
            UiCursor.TestPointerHeld = false;
            var root = new GameObject("Cursor test");
            try
            {
                var director = root.AddComponent<GameDirector>();
                director.BonusLevelsEnabled = false;
                UiRoot ui = UiRoot.Instance;
                Assert.That(ui, Is.Not.Null);
                Assert.That(ui.GetComponent<UiCursorDriver>(), Is.Not.Null, "UiRoot installs the cursor driver where it is enabled");
                yield return Frames(3);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Arrow), "nothing under an off-screen pointer");

                // Menu: JOUER shows the hand.
                yield return new WaitForSecondsRealtime(0.3f);
                var menuButtons = ui.Menu.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                var play = System.Array.Find(menuButtons, b => b.name == "Face" && b.transform.parent.name == "Play");
                Assert.That(play, Is.Not.Null);
                yield return Hover(play.transform);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Hand), "JOUER; hits: " + Hits());
                Assert.That(UiCursor.AppliedKind, Is.EqualTo(UiCursorKind.Hand), "applied to the system cursor");

                // Country screen: the map pans (open hand), closed while held, kept while the drag leaves the map.
                ui.OpenEurope();
                yield return new WaitForSecondsRealtime(0.4f);
                EuropeScreen screen = EuropeScreen.Active;
                Assert.That(screen, Is.Not.Null);
                Assert.That(screen.Visible, Is.True);
                var gestures = screen.Canvas.GetComponentInChildren<EuropeMapGestures>(true);
                Assert.That(gestures, Is.Not.Null);
                yield return Hover(gestures.transform);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Pan), "the Europe map; hits: " + Hits());
                UiCursor.TestPointerHeld = true;
                yield return Frames(2);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.PanGrab), "pressed on the map");
                UiCursor.TestPointerPosition = UiCursor.TestPointerPosition.Value + new Vector2(30f, -20f);
                yield return Frames(2);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.PanGrab), "dragging the map");
                var europeButtons = screen.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                var back = System.Array.Find(europeButtons, b => b.name == "Back");
                Assert.That(back, Is.Not.Null);
                UiCursor.TestPointerPosition = Center(back.transform);
                yield return Frames(2);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.PanGrab), "the drag left the map: still grabbing");
                UiCursor.TestPointerHeld = false;
                yield return Frames(2);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Hand), "released over Back; hits: " + Hits());
                UiCursor.TestPointerHeld = true;
                yield return Frames(2);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Hand), "a press on a button keeps the hand");
                UiCursor.TestPointerHeld = false;
                var heading = System.Array.Find(europeButtons, b => b.name == "Heading taps");
                Assert.That(heading, Is.Not.Null);
                yield return Hover(heading.transform);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Arrow), "the hidden reset tap target never shows the hand; hits: " + Hits());

                // The simulated ad overlay (above every screen): its button shows the hand, its backdrop the arrow.
                System.Threading.Tasks.Task<AdShowResult> notice = SimulatedAdOverlay.aShowNotice("Cursor", "Test");
                yield return Frames(2);
                SimulatedAdOverlay overlay = SimulatedAdOverlay.Current;
                Assert.That(overlay, Is.Not.Null);
                yield return Hover(overlay.ActionButton.transform);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Hand), "the ad's button; hits: " + Hits());
                yield return HoverAt(new Vector2(3f, 3f));
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Arrow), "the ad's backdrop; hits: " + Hits());
                Object.Destroy(overlay.gameObject);
                yield return Frames(2);
                Assert.That(notice.IsCompleted, Is.True);

                // A round: the HUD pause button shows the hand, the field keeps the system arrow.
                ui.CloseEurope();
                yield return null;
                director.StartRound();
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                var hudButtons = ui.Hud.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                var pause = System.Array.Find(hudButtons, b => b.name == "PauseButton");
                Assert.That(pause, Is.Not.Null);
                yield return Hover(pause.transform);
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Hand), "the pause button; hits: " + Hits());
                yield return HoverAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.45f));
                Assert.That(UiCursor.CurrentKind, Is.EqualTo(UiCursorKind.Arrow), "the field; hits: " + Hits());
            }
            finally
            {
                UiCursor.TestPointerPosition = null;
                UiCursor.TestPointerHeld = false;
                UiCursor.EnabledOverride = null;
                if (SimulatedAdOverlay.Current != null) Object.Destroy(SimulatedAdOverlay.Current.gameObject);
                Object.Destroy(root);
                EuropeProgress.ResetProgress();
                PlayerPrefs.DeleteKey(TestKey);
                PlayerPrefs.DeleteKey(TestKey + ".skills");
                EuropeProgress.StorageKey = previousKey;
                SkillProgress.StorageKey = previousSkillsKey;
                SaveData.MemoryOnly = previousMemoryOnly;
            }
            yield return null;
            Assert.That(UiCursor.AppliedKind, Is.EqualTo(UiCursorKind.Arrow), "destroying the UI gives the system arrow back");
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Hover(Transform target)
        {
            yield return HoverAt(Center(target));
        }

        private static IEnumerator HoverAt(Vector2 screenPoint)
        {
            UiCursor.TestPointerPosition = screenPoint;
            yield return Frames(3);
        }

        /// <summary>The screen point of the centre of a UI rect (every canvas of the game is Screen Space Overlay).</summary>
        private static Vector2 Center(Transform target)
        {
            var rt = (RectTransform)target;
            return RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
        }

        /// <summary>Diagnostic: the UI objects under the test pointer, topmost first.</summary>
        private static string Hits()
        {
            EventSystem es = EventSystem.current;
            if (es == null) return "no EventSystem";
            if (!UiCursor.TestPointerPosition.HasValue) return "no test pointer";
            var hits = new List<RaycastResult>();
            es.RaycastAll(new PointerEventData(es) { position = UiCursor.TestPointerPosition.Value }, hits);
            if (hits.Count == 0) return "none at " + UiCursor.TestPointerPosition.Value;
            var names = new List<string>();
            foreach (RaycastResult h in hits)
            {
                if (h.gameObject != null) names.Add(h.gameObject.name);
            }
            return string.Join(", ", names) + " at " + UiCursor.TestPointerPosition.Value;
        }
    }
}
