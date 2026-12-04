// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md 10.6): the hidden list of the bonus levels. On the country screen, typing the word
// "bonus" on a keyboard, or holding the "Europe" title (UiHoldPress: the way in on a phone), opens this popup: one button
// per bonus level game (the three of the rotation, then the three structures of the open field of rule v2.7), each of
// which plays that level at once (GameDirector.StartBonusLevelOf). A design and test aid: nothing on screen points at it,
// and the level played pays its coins like any forced level.
// Built in code like every screen; closed by its FERMER button, a tap outside, or Escape (EuropeScreen.HandleBack).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class BonusLevelListDialog
    {
        /// <summary>The word to type on the country screen.</summary>
        public const string Code = "bonus";

        public const float Width = 900f, RowHeight = 124f, RowGap = 16f, Pad = 44f;

        /// <summary>One line of the list: a game, and for the open field the structure of its coins.</summary>
        public struct Entry
        {
            public BonusLevelMode Mode;
            public BonusLevelKind Kind;

            public Entry(BonusLevelMode mode, BonusLevelKind kind = BonusLevelKind.Race)
            {
                Mode = mode;
                Kind = kind;
            }
        }

        /// <summary>The list, in display order: the rotation first, then the open field of rule v2.7.</summary>
        public static readonly IReadOnlyList<Entry> Entries = new[]
        {
            new Entry(BonusLevelMode.Runner), new Entry(BonusLevelMode.Maze), new Entry(BonusLevelMode.Loop),
            new Entry(BonusLevelMode.Field, BonusLevelKind.Race), new Entry(BonusLevelMode.Field, BonusLevelKind.Hunt),
            new Entry(BonusLevelMode.Field, BonusLevelKind.Mixed),
        };

        private readonly Action<Entry> onPlay;
        private readonly GameObject overlay;
        private readonly Text title, hint, closeLabel;
        private readonly Text[] labels;
        private int typed;   // letters of Code typed so far

        public BonusLevelListDialog(RectTransform safe, Action<Entry> onPlay)
        {
            this.onPlay = onPlay;
            Image backdrop = UiKit.FullScreen(safe, "Bonus level list backdrop", UiKit.WithAlpha(UiKit.Navy, 0.86f), true);
            backdrop.rectTransform.offsetMin = new Vector2(-4000f, -4000f);   // also over the bands outside the safe area
            backdrop.rectTransform.offsetMax = new Vector2(4000f, 4000f);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            Untinted(backdropButton, backdrop);
            UiKit.Wire(backdropButton, "Close bonus level list", Close);
            overlay = backdrop.gameObject;

            int rows = Entries.Count;
            float height = Pad + 90f + 56f + rows * (RowHeight + RowGap) + 20f + RowGap + RowHeight + Pad;
            RectTransform dialog = UiKit.Rect("Bonus level list", backdrop.transform);
            UiKit.Place(dialog, UiKit.Center, Vector2.zero, new Vector2(Width, height));
            Image bg = UiKit.Rounded(dialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f, true);
            UiKit.Stretch(bg.rectTransform);
            Untinted(bg.gameObject.AddComponent<Button>(), bg);   // taps on the dialog itself must not reach the backdrop

            float y = 0.5f * height - Pad - 45f;
            title = UiKit.Label(dialog, "Title", 58, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(title.rectTransform, UiKit.Center, new Vector2(0f, y), new Vector2(Width - 2f * Pad, 90f));
            y -= 45f + 28f;
            hint = UiKit.Label(dialog, "Hint", 28, new Color32(135, 171, 204, 255), TextAnchor.MiddleCenter, false);
            UiKit.Place(hint.rectTransform, UiKit.Center, new Vector2(0f, y), new Vector2(Width - 2f * Pad, 56f));
            y -= 28f;

            labels = new Text[rows];
            PlayButtons = new Button[rows];
            var size = new Vector2(Width - 2f * Pad, RowHeight);
            for (int k = 0; k < rows; k++)
            {
                Entry entry = Entries[k];
                Color fill = entry.Mode == BonusLevelMode.Field ? UiKit.NavyLight : (Color)new Color32(34, 154, 148, 255);
                y -= RowGap + 0.5f * RowHeight;
                PlayButtons[k] = UiKit.Btn(dialog, "Play " + NameKey(entry), size, fill, 40f, 42, UiKit.Light, () => Play(entry), out labels[k]);
                UiKit.Place((RectTransform)PlayButtons[k].transform, UiKit.Center, new Vector2(0f, y), size);
                y -= 0.5f * RowHeight;
            }
            y -= 20f + RowGap + 0.5f * RowHeight;
            var closeSize = new Vector2(420f, RowHeight);
            CloseButton = UiKit.Btn(dialog, "Close", closeSize, UiKit.PanelNavy, 40f, 40, UiKit.Light, Close, out closeLabel);
            UiKit.Place((RectTransform)CloseButton.transform, UiKit.Center, new Vector2(0f, y), closeSize);

            overlay.SetActive(false);
        }

        public bool IsOpen => overlay != null && overlay.activeSelf;

        /// <summary>The buttons of the list, in Entries order, and the close button (tests press them).</summary>
        public Button[] PlayButtons { get; }
        public Button CloseButton { get; }

        /// <summary>The text key of an entry's name: the game's ("bonus.mode.maze"), or the structure's for the open field ("bonus.kind.hunt").</summary>
        public static string NameKey(Entry entry)
        {
            return BonusLevelHud.ModeNameKey(entry.Mode) ?? BonusLevelHud.KindNameKey(entry.Kind);
        }

        /// <summary>
        /// A character typed on the country screen: true when it completes the word Code (the caller opens the list). Case
        /// does not matter; a wrong letter starts the word over (it may itself be the first letter).
        /// </summary>
        public bool Type(char c)
        {
            c = char.ToLowerInvariant(c);
            if (c == Code[typed]) typed++;
            else typed = c == Code[0] ? 1 : 0;
            if (typed < Code.Length) return false;
            typed = 0;
            return true;
        }

        /// <summary>Forgets the letters typed so far (the screen was hidden).</summary>
        public void ResetTyping() => typed = 0;

        public void Open()
        {
            typed = 0;
            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();
            Refresh();
            UiKit.Deselect();
        }

        public void Close()
        {
            if (overlay != null) overlay.SetActive(false);
            UiKit.Deselect();
        }

        /// <summary>Rewrites the texts (opening, language change).</summary>
        public void Refresh()
        {
            title.text = Strings.Get("bonus.list.title");
            hint.text = Strings.Get("bonus.list.hint");
            closeLabel.text = Strings.Get("bonus.shop.close");
            for (int k = 0; k < labels.Length; k++)
            {
                Entry entry = Entries[k];
                string name = Strings.Get(NameKey(entry));
                labels[k].text = entry.Mode == BonusLevelMode.Field ? Strings.Format("bonus.list.field", name) : name;
            }
        }

        private void Play(Entry entry)
        {
            Close();
            onPlay?.Invoke(entry);
        }

        private static void Untinted(Button button, Graphic graphic)
        {
            button.transition = Selectable.Transition.None;
            button.targetGraphic = null;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            graphic.canvasRenderer.SetColor(Color.white);
        }
    }
}
