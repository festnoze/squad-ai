// Contract 15.9: the drop-down list of the "Fond de carte" / "Map background" row of the Options (GroundPicker in
// SettingsPanel). Opening it from the button (every choice: Random, Classic, then every picture of the folder, the
// current one highlighted and in view), picking a row (stored, shown on the button, closed), closing without change (a tap
// outside, Escape / back, Enter, the panel closing), the scrolling parts (a list longer than its viewport, mask, inertia,
// a permanent scrollbar, thumb-sized rows) and the labels following a language change while it is open. Nothing here
// names a picture: the counts follow GroundPictures.Entries, whatever the folder holds. SaveData runs in memory only and
// the ground choice and the language are restored.
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Tests
{
    public sealed class GroundPickerTests
    {
        private bool savedMemoryOnly;
        private string savedChoice;
        private int savedLanguage;
        private UiRoot ui;

        [SetUp]
        public void SetUp()
        {
            savedMemoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            savedChoice = SaveData.GroundPicture;
            savedLanguage = Strings.Language;
            Strings.Language = Strings.French;
            ui = UiRoot.Create(null);
            ui.OpenOptions();
        }

        [TearDown]
        public void TearDown()
        {
            if (ui != null) Object.DestroyImmediate(ui.gameObject);
            ui = null;
            Strings.Language = savedLanguage;
            SaveData.GroundPicture = savedChoice;
            SaveData.MemoryOnly = savedMemoryOnly;
        }

        private Button GroundButton()
        {
            Button b = System.Array.Find(ui.Settings.Canvas.GetComponentsInChildren<Button>(true), x => x.name == "Ground picture");
            Assert.IsNotNull(b, "the ground picture button");
            return b;
        }

        private GroundPicker OpenList()
        {
            GroundButton().onClick.Invoke();
            Assert.IsTrue(ui.Settings.GroundListOpen, "the button opens the list");
            return ui.Settings.GroundList;
        }

        /// <summary>The fixed choices before the pictures: Random and Classic.</summary>
        private const int Fixed = 2;

        private static int ExpectedCount => GroundPictures.Entries.Count + Fixed;

        [Test]
        public void GroundList_OpensWithEveryChoiceAndTheCurrentOneHighlighted()
        {
            SaveData.GroundPicture = GroundPictures.Random;
            Assert.IsFalse(ui.Settings.GroundListOpen, "closed until the button is tapped");
            GroundPicker list = OpenList();
            Assert.AreEqual(ExpectedCount, list.Count, "Random, Classic and every picture");
            Assert.AreEqual(GroundPictures.Random, list.ChoiceAt(0));
            Assert.AreEqual(GroundPictures.Classic, list.ChoiceAt(1));
            for (int i = 0; i < list.Count; i++)
            {
                Assert.AreEqual(GroundPictures.Label(list.ChoiceAt(i)), list.LabelAt(i), "row " + i);
                if (i >= Fixed) Assert.AreEqual(GroundPictures.MenuOrder[i - Fixed].File, list.ChoiceAt(i), "the pictures in the menu order");
            }
            Assert.AreEqual(0, list.SelectedIndex);
            Assert.AreEqual(UiKit.Light, list.RowFaceColor(0), "the current choice is highlighted");
            if (list.Count > 1) Assert.AreEqual(GroundPicker.RowColor, list.RowFaceColor(1));
            // Over every Options row: the backdrop is the canvas's last child, and it covers the whole canvas.
            Transform backdrop = list.Backdrop.transform;
            Assert.AreEqual(ui.Settings.CanvasRect, backdrop.parent);
            Assert.AreEqual(backdrop.parent.childCount - 1, backdrop.GetSiblingIndex());
            Assert.AreEqual(Vector2.zero, ((RectTransform)backdrop).anchorMin);
            Assert.AreEqual(Vector2.one, ((RectTransform)backdrop).anchorMax);
        }

        [Test]
        public void GroundList_PickingARowStoresItShowsItAndCloses()
        {
            SaveData.GroundPicture = GroundPictures.Random;
            GroundPicker list = OpenList();
            int index = list.Count - 1;   // the last picture (Classic when the folder is empty)
            string choice = list.ChoiceAt(index);
            list.RowButton(index).onClick.Invoke();
            Assert.IsFalse(ui.Settings.GroundListOpen, "a pick closes the list");
            Assert.AreEqual(choice, SaveData.GroundPicture, "the choice is stored");
            Text label = GroundButton().GetComponentInChildren<Text>(true);
            Assert.AreEqual(GroundPictures.Label(choice), label.text, "the button shows it");
            // Settings.Visible is not checked: without a GameDirector (state Boot) UiRoot never shows the Options, so it
            // is false here whatever the list does.

            // Opening again highlights the new choice.
            list = OpenList();
            Assert.AreEqual(index, list.SelectedIndex);
            list.RowButton(1).onClick.Invoke();
            Assert.AreEqual(GroundPictures.Classic, SaveData.GroundPicture);
        }

        [Test]
        public void GroundList_ClosesWithoutChangeOnAnOutsideTapEscapeEnterOrClose()
        {
            SaveData.GroundPicture = GroundPictures.Classic;
            GroundPicker list = OpenList();
            list.Backdrop.onClick.Invoke();   // a tap outside the list (also over the panel's Close button)
            Assert.IsFalse(ui.Settings.GroundListOpen);
            Assert.AreEqual(GroundPictures.Classic, SaveData.GroundPicture, "an outside tap changes nothing");

            OpenList();
            ui.Settings.CloseGroundList();   // what UiRoot.HandleBack does on Escape / Android back
            Assert.IsFalse(ui.Settings.GroundListOpen);
            Assert.AreEqual(GroundPictures.Classic, SaveData.GroundPicture);

            OpenList();
            Assert.IsTrue(ui.Settings.PrimaryAction());   // Enter: closes the list, not the Options
            Assert.IsFalse(ui.Settings.GroundListOpen);
            Assert.AreEqual(GroundPictures.Classic, SaveData.GroundPicture);

            // The panel hiding closes the list (UiRoot.CloseOptions hides it; without a GameDirector the panel is never
            // shown by UiRoot, so it is shown and hidden directly here).
            ui.Settings.SetVisible(true, true);
            OpenList();
            ui.Settings.SetVisible(false, true);
            Assert.IsFalse(ui.Settings.GroundListOpen);
            Assert.AreEqual(GroundPictures.Classic, SaveData.GroundPicture);
        }

        [Test]
        public void GroundList_IsLongerThanItsViewportAndScrolls()
        {
            GroundPicker list = OpenList();
            Assert.That(list.Count, Is.GreaterThan(GroundPicker.MaxVisibleRows), "the folder holds more pictures than the list shows at once");
            Assert.AreEqual(list.Count * GroundPicker.RowHeight, list.Content.rect.height, 0.01f);
            Assert.That(list.Content.rect.height, Is.GreaterThan(list.Viewport.rect.height), "the content is taller than the viewport");
            Assert.That(list.Viewport.rect.height, Is.LessThanOrEqualTo(GroundPicker.MaxVisibleRows * GroundPicker.RowHeight + 0.01f));
            ScrollRect scroll = list.Scroll;
            Assert.IsTrue(scroll.vertical);
            Assert.IsFalse(scroll.horizontal);
            Assert.IsTrue(scroll.inertia, "a flick keeps scrolling (touch)");
            Assert.That(scroll.scrollSensitivity, Is.GreaterThan(0f), "the mouse wheel scrolls");
            Assert.AreSame(list.Viewport, scroll.viewport);
            Assert.AreSame(list.Content, scroll.content);
            Assert.IsNotNull(list.Viewport.GetComponent<RectMask2D>(), "the viewport clips the rows");
            Assert.AreSame(list.Scrollbar, scroll.verticalScrollbar);
            Assert.AreEqual(ScrollRect.ScrollbarVisibility.Permanent, scroll.verticalScrollbarVisibility, "a visible scrollbar");
            Assert.AreEqual(Scrollbar.Direction.BottomToTop, list.Scrollbar.direction);
            Assert.IsNotNull(list.Scrollbar.handleRect);
            Assert.That(GroundPicker.ScrollbarWidth, Is.GreaterThanOrEqualTo(40f), "the mouse can grab the bar");
            Assert.That(GroundPicker.RowHeight - GroundPicker.RowGap, Is.GreaterThanOrEqualTo(88f), "rows big enough for a thumb");
            // Every row is a button inside the scrolled content (the drag goes to the ScrollRect, uGUI cancels the click).
            for (int i = 0; i < list.Count; i++)
            {
                Assert.IsTrue(list.RowButton(i).transform.IsChildOf(list.Content));
                Assert.IsNull(list.RowButton(i).GetComponent<ScrollRect>());
            }
            // The list fits the screen: never wider than the canvas reference width.
            Assert.That(list.List.sizeDelta.x * list.List.localScale.x, Is.LessThanOrEqualTo(UiKit.RefWidth));
        }

        [Test]
        public void GroundList_ShowsTheCurrentChoiceOnOpen()
        {
            int pictures = GroundPictures.MenuOrder.Count;
            Assert.That(pictures, Is.GreaterThan(0), "the folder holds pictures");
            foreach (int k in new[] { pictures - 1, pictures / 2 })
            {
                string choice = GroundPictures.MenuOrder[k].File;
                SaveData.GroundPicture = choice;
                GroundPicker list = OpenList();
                Assert.AreEqual(k + Fixed, list.SelectedIndex);
                Assert.AreEqual(choice, list.ChoiceAt(list.SelectedIndex));
                Assert.IsTrue(list.RowVisible(list.SelectedIndex), "the current choice is scrolled into view (row " + list.SelectedIndex + ")");
                Assert.AreEqual(UiKit.Light, list.RowFaceColor(list.SelectedIndex));
                list.Backdrop.onClick.Invoke();
            }
            // Random, the first row, shows the top of the list.
            SaveData.GroundPicture = GroundPictures.Random;
            GroundPicker top = OpenList();
            Assert.AreEqual(0f, top.Content.anchoredPosition.y, 0.01f);
            Assert.IsTrue(top.RowVisible(0));
        }

        [Test]
        public void GroundList_LabelsFollowALanguageChangeWhileOpen()
        {
            SaveData.GroundPicture = GroundPictures.Classic;
            GroundPicker list = OpenList();
            Assert.AreEqual(Strings.Get("ground.random", Strings.French), list.LabelAt(0));
            Strings.Language = Strings.English;
            ui.Settings.Relabel();
            Assert.IsTrue(ui.Settings.GroundListOpen, "still open");
            Assert.AreEqual(Strings.Get("ground.random", Strings.English), list.LabelAt(0));
            for (int i = 0; i < list.Count; i++) Assert.AreEqual(GroundPictures.Label(list.ChoiceAt(i)), list.LabelAt(i), "row " + i);
            Assert.AreEqual(GroundPictures.Classic, list.ChoiceAt(list.SelectedIndex), "the current choice stays highlighted");
        }
    }
}
