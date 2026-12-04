// EditMode checks of the UI mouse cursor (contract 15.10, UI/UiCursor.cs): the pure decision on small hierarchies (hint
// first, interactable button, disabled or greyed button, surfaces without transition, nested hint, pressed kind, no hit),
// the controls of the game's kit (UiKit.Btn, UiSwitch, UiSegments, UiVolumeSlider), the platform switch and the install
// from UiRoot, and the three drawn cursors (size, format, hot spot on the drawing, opaque light and dark pixels). One test
// writes the drawn cursors enlarged to TestResults/cursors.png for the visual check.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Tests
{
    public class UiCursorTests
    {
        private readonly List<GameObject> made = new List<GameObject>();
        private bool? savedOverride;

        [SetUp]
        public void SetUp()
        {
            savedOverride = UiCursor.EnabledOverride;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in made)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            made.Clear();
            UiCursor.EnabledOverride = savedOverride;
        }

        private GameObject Make(string name, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            else made.Add(go);
            return go;
        }

        private Button MakeButton(string name, Transform parent)
        {
            GameObject go = Make(name, parent);
            var image = go.AddComponent<Image>();
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            return button;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The decision.

        [Test]
        public void Cursor_KindValuesAreNeverRenumbered()
        {
            Assert.AreEqual(0, (int)UiCursorKind.Arrow);
            Assert.AreEqual(1, (int)UiCursorKind.Hand);
            Assert.AreEqual(2, (int)UiCursorKind.Pan);
            Assert.AreEqual(3, (int)UiCursorKind.PanGrab);
        }

        [Test]
        public void Decide_NoHitGivesTheArrow()
        {
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(null, false, null));
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(null, true, null));
            Assert.IsNull(UiCursor.HintAt(null));
            Assert.IsNull(UiCursor.NearestHint(null));
            GameObject plain = Make("Plain");
            Make("Child", plain.transform);
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(plain.transform.GetChild(0).gameObject, false, null), "nothing on the walk");
        }

        [Test]
        public void Decide_InteractableButtonGivesTheHandFromItselfAndFromItsLabel()
        {
            GameObject root = Make("Screen");
            Button button = MakeButton("Play", root.transform);
            GameObject label = Make("Label", button.transform);
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(button.gameObject, false, null));
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(label, false, null), "the walk goes up from the hit to the button");
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(root, false, null), "above the button: nothing");
        }

        [Test]
        public void Decide_GreyedDisabledOrSurfaceButtonsNeverShowTheHand()
        {
            GameObject root = Make("Screen");
            UiCursor.Hint(root, UiCursorKind.Pan, UiCursorKind.PanGrab);
            Button button = MakeButton("Locked", root.transform);

            button.interactable = false;
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(button.gameObject, false, null), "a non-interactable button ends the walk with the arrow");
            Assert.IsFalse(UiCursor.IsClickable(button));

            button.interactable = true;
            button.transition = Selectable.Transition.None;
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(button.gameObject, false, null), "a dialog blocker or backdrop (no transition) is a surface");

            button.transition = Selectable.Transition.ColorTint;
            button.enabled = false;
            Assert.AreEqual(UiCursorKind.Pan, UiCursor.Decide(button.gameObject, false, null), "a disabled Selectable is skipped: the area's hint answers");
        }

        [Test]
        public void Decide_HintComesFirstAndNestedButtonsStillShowTheHand()
        {
            GameObject area = Make("Map area");
            UiCursorHint hint = UiCursor.Hint(area, UiCursorKind.Pan, UiCursorKind.PanGrab);
            GameObject image = Make("Map image", area.transform);
            Button node = MakeButton("Node", area.transform);

            Assert.AreEqual(UiCursorKind.Pan, UiCursor.Decide(image, false, null));
            Assert.AreEqual(UiCursorKind.Pan, UiCursor.Decide(area, false, null));
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(node.gameObject, false, null), "a button inside the area is met first");
            Assert.AreSame(hint, UiCursor.HintAt(image));
            Assert.IsNull(UiCursor.HintAt(node.gameObject), "the walk stops on the button");
            Assert.AreSame(hint, UiCursor.NearestHint(node.gameObject), "the area's hint is still found above the button");

            // A hint on the button itself wins over the button (the hidden reset tap target of the country screen).
            UiCursor.Hint(node.gameObject, UiCursorKind.Arrow, UiCursorKind.Arrow);
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(node.gameObject, false, null));

            // A disabled hint is not there.
            hint.enabled = false;
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(image, false, null));
            Assert.IsNull(UiCursor.NearestHint(image));
        }

        [Test]
        public void Decide_PressedKindHoldsWhileThePressThatStartedOnTheHintIsHeld()
        {
            GameObject area = Make("Map area");
            UiCursorHint hint = UiCursor.Hint(area, UiCursorKind.Pan, UiCursorKind.PanGrab);
            GameObject image = Make("Map image", area.transform);
            GameObject other = Make("Bar");
            Button back = MakeButton("Back", other.transform);

            Assert.AreEqual(UiCursorKind.PanGrab, UiCursor.Decide(image, true, hint), "held after a press on the hint");
            Assert.AreEqual(UiCursorKind.Pan, UiCursor.Decide(image, false, hint), "released");
            Assert.AreEqual(UiCursorKind.Pan, UiCursor.Decide(image, true, null), "held, but the press started elsewhere");
            Assert.AreEqual(UiCursorKind.PanGrab, UiCursor.Decide(back.gameObject, true, hint), "the drag left the map: still grabbing");
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(back.gameObject, true, null));
            hint.enabled = false;
            Assert.AreEqual(UiCursorKind.Arrow, UiCursor.Decide(image, true, hint), "a hint that went away releases the grab");
        }

        [Test]
        public void IsClickable_CoversTheControlTypesOfTheGame()
        {
            GameObject root = Make("Screen");
            Assert.IsTrue(UiCursor.IsClickable(Make("Toggle", root.transform).AddComponent<Toggle>()));
            Assert.IsTrue(UiCursor.IsClickable(Make("Slider", root.transform).AddComponent<Slider>()));
            Assert.IsTrue(UiCursor.IsClickable(Make("Scrollbar", root.transform).AddComponent<Scrollbar>()));
            Selectable plain = Make("Drag area", root.transform).AddComponent<Selectable>();
            Assert.IsFalse(UiCursor.IsClickable(plain), "a plain Selectable is a raycast surface (the skill tree drag area)");
            GameObject volume = Make("Volume", root.transform);
            volume.AddComponent<UiSliderInput>();
            Selectable volumeSelectable = volume.AddComponent<Selectable>();
            Assert.IsTrue(UiCursor.IsClickable(volumeSelectable), "the code-built volume slider");
            Assert.IsFalse(UiCursor.IsClickable(null));
        }

        [Test]
        public void Decide_TheKitControlsShowTheHand()
        {
            GameObject root = Make("Panel");
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(1000f, 1000f);

            Button kit = UiKit.Btn(rect, "Kit button", new Vector2(200f, 80f), UiKit.NavyLight, 40f, 30, UiKit.Light, null, out Text label);
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(kit.gameObject, false, null), "UiKit.Btn");
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(label.gameObject, false, null), "its label");

            var sw = new UiSwitch(rect, Vector2.zero, null);
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(sw.Rect.gameObject, false, null), "UiSwitch");

            new UiSegments(rect, new Vector2(0f, -200f), new[] { "options.lang_fr", "options.lang_en" }, 110f, 84f, null);
            Transform segment = rect.Find("Segment1");
            Assert.IsNotNull(segment);
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(segment.gameObject, false, null), "UiSegments");

            new UiVolumeSlider(rect, "Music", -400f, -250f, -180f, 180f, () => 0.5f, v => { }, null);
            Transform track = rect.Find("Music slider");
            Transform mute = rect.Find("Music mute");
            Assert.IsNotNull(track);
            Assert.IsNotNull(mute);
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(track.gameObject, false, null), "the volume slider's hit area");
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(track.GetChild(0).gameObject, false, null), "its track");
            Assert.AreEqual(UiCursorKind.Hand, UiCursor.Decide(mute.gameObject, false, null), "the mute icon button");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Platform switch and install.

        [Test]
        public void Platform_WindowsOnlyAndOverridable()
        {
            Assert.IsTrue(UiCursor.IsSupportedPlatform(RuntimePlatform.WindowsPlayer));
            Assert.IsTrue(UiCursor.IsSupportedPlatform(RuntimePlatform.WindowsEditor));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.Android));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.IPhonePlayer));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.OSXPlayer));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.OSXEditor));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.LinuxPlayer));
            Assert.IsFalse(UiCursor.IsSupportedPlatform(RuntimePlatform.WebGLPlayer));

            UiCursor.EnabledOverride = null;
            Assert.AreEqual(UiCursor.IsSupportedPlatform(Application.platform), UiCursor.Enabled, "no override: the platform rule");

            GameObject host = Make("Host");
            UiCursor.EnabledOverride = false;
            Assert.IsFalse(UiCursor.Enabled);
            Assert.IsNull(UiCursor.Install(host), "off: nothing installed");
            Assert.IsNull(host.GetComponent<UiCursorDriver>(), "off: no per-frame component");

            UiCursor.EnabledOverride = true;
            Assert.IsTrue(UiCursor.Enabled);
            UiCursorDriver driver = UiCursor.Install(host);
            Assert.IsNotNull(driver);
            Assert.AreSame(driver, UiCursor.Install(host), "installed once");
            Assert.AreEqual(1, host.GetComponents<UiCursorDriver>().Length);
        }

        [Test]
        public void Install_UiRootAddsTheDriverOnlyWhereEnabled()
        {
            UiCursor.EnabledOverride = true;
            UiRoot on = UiRoot.Create(null);
            try
            {
                Assert.IsNotNull(on.GetComponent<UiCursorDriver>(), "UiRoot.Create installs the driver");
            }
            finally
            {
                Object.DestroyImmediate(on.gameObject);
            }

            UiCursor.EnabledOverride = false;
            UiRoot off = UiRoot.Create(null);
            try
            {
                Assert.IsNull(off.GetComponent<UiCursorDriver>(), "Android and iOS: no cursor component");
            }
            finally
            {
                Object.DestroyImmediate(off.gameObject);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The drawn cursors.

        [Test]
        public void Size_FollowsTheScreenDpi()
        {
            Assert.AreEqual(32, UiCursor.SizeFor(0f), "unknown DPI");
            Assert.AreEqual(32, UiCursor.SizeFor(-5f));
            Assert.AreEqual(32, UiCursor.SizeFor(float.NaN));
            Assert.AreEqual(32, UiCursor.SizeFor(96f), "100 %");
            Assert.AreEqual(32, UiCursor.SizeFor(110f));
            Assert.AreEqual(48, UiCursor.SizeFor(120f), "125 %");
            Assert.AreEqual(48, UiCursor.SizeFor(144f), "150 %");
            Assert.AreEqual(64, UiCursor.SizeFor(168f), "175 %");
            Assert.AreEqual(64, UiCursor.SizeFor(192f), "200 %");
            Assert.AreEqual(UiCursor.MaxSize, UiCursor.SizeFor(400f), "capped");
        }

        [Test]
        public void Draw_ArrowIsTheSystemCursor()
        {
            Assert.IsNull(UiCursor.DrawCursor(UiCursorKind.Arrow, 32, out _));
            Assert.IsNull(UiCursor.DrawPixels(UiCursorKind.Arrow, 32, out _));
            Assert.IsNull(UiCursor.PictureName(UiCursorKind.Arrow));
            Assert.AreEqual("hand", UiCursor.PictureName(UiCursorKind.Hand));
            Assert.AreEqual("pan", UiCursor.PictureName(UiCursorKind.Pan));
            Assert.AreEqual("pan-grab", UiCursor.PictureName(UiCursorKind.PanGrab));
        }

        [TestCase(UiCursorKind.Hand, 32)]
        [TestCase(UiCursorKind.Pan, 32)]
        [TestCase(UiCursorKind.PanGrab, 32)]
        [TestCase(UiCursorKind.Hand, 48)]
        [TestCase(UiCursorKind.Pan, 64)]
        [TestCase(UiCursorKind.PanGrab, 64)]
        public void Draw_TextureIsACursorTextureWithItsHotSpotOnTheShape(UiCursorKind kind, int size)
        {
            Texture2D tex = UiCursor.DrawCursor(kind, size, out Vector2 hot);
            try
            {
                Assert.IsNotNull(tex);
                Assert.AreEqual(size, tex.width);
                Assert.AreEqual(size, tex.height);
                Assert.AreEqual(TextureFormat.RGBA32, tex.format, "Cursor.SetCursor needs RGBA32");
                Assert.AreEqual(1, tex.mipmapCount, "no mip chain");
                Assert.IsTrue(tex.isReadable, "readable");
                Assert.That(hot.x, Is.InRange(0f, size - 1f), "hot spot x inside");
                Assert.That(hot.y, Is.InRange(0f, size - 1f), "hot spot y inside");

                Color32[] px = tex.GetPixels32();
                int opaque = 0, light = 0, dark = 0, clear = 0;
                foreach (Color32 c in px)
                {
                    if (c.a == 0) clear++;
                    if (c.a < 230) continue;
                    opaque++;
                    float lum = (0.299f * c.r + 0.587f * c.g + 0.114f * c.b) / 255f;
                    if (lum > 0.8f) light++;
                    if (lum < 0.35f) dark++;
                }
                Assert.That(opaque, Is.GreaterThan(size * size * 0.15f), kind + " is a solid shape");
                Assert.That(light, Is.GreaterThan(size * size * 0.08f), kind + " has its white fill");
                Assert.That(dark, Is.GreaterThan(size), kind + " has its dark outline");
                Assert.That(clear, Is.GreaterThan(size * size * 0.15f), kind + " leaves transparent space around the shape");

                // The hot spot lies on the drawing (an opaque pixel within 12 % of the side).
                int reach = Mathf.CeilToInt(size * 0.12f);
                int hx = Mathf.RoundToInt(hot.x), hy = Mathf.RoundToInt(hot.y);
                bool near = false;
                for (int dy = -reach; dy <= reach && !near; dy++)
                {
                    for (int dx = -reach; dx <= reach && !near; dx++)
                    {
                        int x = hx + dx, yTop = hy + dy;
                        if (x < 0 || x >= size || yTop < 0 || yTop >= size) continue;
                        if (px[(size - 1 - yTop) * size + x].a >= 128) near = true;
                    }
                }
                Assert.IsTrue(near, kind + ": the hot spot " + hot + " is on the shape");
            }
            finally
            {
                if (tex != null) Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void Draw_HotSpotsAreWhereTheDesignSaysAndScaleWithTheSize()
        {
            UiCursor.DrawPixels(UiCursorKind.Hand, 32, out Vector2 hand32);
            UiCursor.DrawPixels(UiCursorKind.Hand, 64, out Vector2 hand64);
            Assert.AreEqual(UiCursor.HotSpotUnits(UiCursorKind.Hand) * UiCursor.DrawScale, hand32, "32 px: the design grid, reduced by DrawScale");
            Assert.AreEqual(hand32 * 2f, hand64, "64 px: twice");
            Assert.Less(hand32.y, 4f, "the pointing hand clicks with its fingertip, at the top");
            UiCursor.DrawPixels(UiCursorKind.Pan, 32, out Vector2 pan);
            UiCursor.DrawPixels(UiCursorKind.PanGrab, 32, out Vector2 grab);
            Assert.That(pan.x, Is.InRange(12f, 20f), "the open hand's hot spot is the palm centre");
            Assert.That(pan.y, Is.InRange(14f, 24f));
            Assert.That(grab.x, Is.InRange(12f, 20f), "the fist's hot spot is its centre");
            Assert.That(grab.y, Is.InRange(14f, 24f));
        }

        /// <summary>Not a check: writes the drawn cursors enlarged, on light, navy and green grounds, for the lead to look at.</summary>
        [Test]
        public void Draw_WritesTheCursorSheetForTheVisualCheck()
        {
            int[] sizes = { 32, 48, 64 };
            UiCursorKind[] kinds = { UiCursorKind.Hand, UiCursorKind.Pan, UiCursorKind.PanGrab };
            Color32[] grounds = { new Color32(0xF3, 0xEE, 0xE8, 255), new Color32(0x1E, 0x2A, 0x4D, 255), new Color32(0x6A, 0x9A, 0x5A, 255) };
            const int cell = 256, gap = 16;
            int width = gap + kinds.Length * grounds.Length * (cell + gap);
            int height = gap + sizes.Length * (cell + gap);
            var sheet = new Color32[width * height];
            for (int i = 0; i < sheet.Length; i++) sheet[i] = new Color32(128, 128, 128, 255);

            for (int si = 0; si < sizes.Length; si++)
            {
                int size = sizes[si];
                int zoom = cell / size;
                for (int ki = 0; ki < kinds.Length; ki++)
                {
                    Color32[] px = UiCursor.DrawPixels(kinds[ki], size, out Vector2 hot);
                    for (int gi = 0; gi < grounds.Length; gi++)
                    {
                        int ox = gap + (ki * grounds.Length + gi) * (cell + gap);
                        int oyTop = gap + si * (cell + gap);
                        Color32 g = grounds[gi];
                        for (int yTop = 0; yTop < size; yTop++)
                        {
                            for (int x = 0; x < size; x++)
                            {
                                Color32 c = px[(size - 1 - yTop) * size + x];
                                float a = c.a / 255f;
                                var o = new Color32((byte)(c.r * a + g.r * (1f - a)), (byte)(c.g * a + g.g * (1f - a)),
                                                    (byte)(c.b * a + g.b * (1f - a)), 255);
                                for (int zy = 0; zy < zoom; zy++)
                                {
                                    for (int zx = 0; zx < zoom; zx++)
                                        Put(sheet, width, height, ox + x * zoom + zx, oyTop + yTop * zoom + zy, o);
                                }
                            }
                        }
                        // The hot spot: a small red cross.
                        int hx = ox + Mathf.RoundToInt(hot.x * zoom), hy = oyTop + Mathf.RoundToInt(hot.y * zoom);
                        for (int d = -4; d <= 4; d++)
                        {
                            Put(sheet, width, height, hx + d, hy, new Color32(255, 0, 0, 255));
                            Put(sheet, width, height, hx, hy + d, new Color32(255, 0, 0, 255));
                        }
                    }
                }
            }

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                tex.SetPixels32(sheet);
                tex.Apply(false, false);
                string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "TestResults");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "cursors.png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Assert.IsTrue(File.Exists(path));
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        /// <summary>Writes a pixel given from the top left (Texture2D rows start at the bottom).</summary>
        private static void Put(Color32[] sheet, int width, int height, int x, int yTop, Color32 c)
        {
            if (x < 0 || x >= width || yTop < 0 || yTop >= height) return;
            sheet[(height - 1 - yTop) * width + x] = c;
        }
    }
}
