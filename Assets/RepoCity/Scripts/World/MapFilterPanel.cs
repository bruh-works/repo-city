using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The map's filter panel, top left under the header: a search box (/ or F) with suggestions as you type, the
    /// filters picked so far as chips (click one to drop it), toggles for the city's districts and its real cities, and
    /// how many repos match. While typing: Up and Down pick a suggestion, Enter or Tab takes it, Esc leaves the box, and
    /// Backspace in an empty box drops the last filter. Outside the box: Backspace drops the last filter, Delete clears
    /// them all. Gamepad: the D-pad moves between the toggles and X flips one. Built in code with Unity's own uGUI
    /// (InputField, Button), like the rest of the map's overlay.
    /// </summary>
    public class MapFilterPanel
    {
        const float Width = 440f, Pad = 14f, FieldH = 42f, RowH = 34f, ChipH = 28f, Gap = 6f;
        const int MaxRows = 8;
        static readonly Color Back = new Color(0.004f, 0.026f, 0.014f, 0.86f);
        static readonly Color FieldBack = new Color(0.02f, 0.075f, 0.042f, 1f);
        static readonly Color Ink = new Color(0.75f, 1f, 0.8f), Dim = new Color(0.5f, 0.66f, 0.56f);
        static readonly Color Off = new Color(0.035f, 0.075f, 0.05f, 0.95f);
        static readonly Color CityColor = new Color(0.45f, 0.85f, 1f);
        static readonly Color Selected = new Color(0.07f, 0.24f, 0.13f, 1f);

        class ChipView { public MapFilter.Chip chip; public RectTransform rt; public Image back, dot; public Text text; }
        class Row { public RectTransform rt; public Image back, dot; public Text text, detail; }

        readonly MapFilter filter;
        readonly RectTransform root;
        readonly Font font;
        readonly Sprite dotSprite;
        RectTransform panel, suggestBox;
        Image focusFrame;
        InputField input;
        Text districtsTitle, citiesTitle, countText;
        readonly List<ChipView> active = new List<ChipView>();
        readonly List<ChipView> toggles = new List<ChipView>(); // the districts, then the real cities
        int districtToggles;
        readonly List<Row> rows = new List<Row>();
        readonly List<MapFilter.Suggestion> shown = new List<MapFilter.Suggestion>();
        int selected, padFocus = -1, focusedUntil = -1, focusedAt = -10, seenVersion = -1, togglesFor = -1;
        bool reactivate, wasEmpty = true;
        // A pad's search (typing can't be done on one): which kind RB is listing, -1 none.
        int browseKind = -1;
        static readonly string[] BrowseKinds = { "language:", "country:", "city:", "repo:" };

        /// <summary>A pad is picking from a kind's list (RB): the D-pad walks it, X adds the one it's on.</summary>
        public bool Browsing => browseKind >= 0;
        /// <summary>For tests: RB on the map, as a pad presses it.</summary>
        public void TestBrowse() => Browse(browseKind + 1);

        public MapFilterPanel(MapFilter filter, RectTransform root, Font font, Sprite dot)
        {
            this.filter = filter;
            this.root = root;
            this.font = font;
            dotSprite = dot;
            Build();
        }

        /// <summary>The search box has the keyboard, or had it last frame (Esc and Enter leave it on the frame they land).</summary>
        public bool TakesKeys => input.isFocused || focusedUntil >= Time.frameCount;
        public bool Typing => input.isFocused;
        public string Text => input.text;
        public bool SuggestionsOpen => suggestBox.gameObject.activeSelf;
        public IReadOnlyList<MapFilter.Suggestion> Shown => shown;
        public int SelectedRow => selected;
        /// <summary>For tests: the chip labels shown, in order.</summary>
        public List<string> ChipLabels { get { var l = new List<string>(); foreach (var v in active) if (v.rt.gameObject.activeSelf) l.Add(v.chip.Label); return l; } }

        /// <summary>The panel (or its suggestions) is under this screen point: clicks there aren't for the map.</summary>
        public bool Covers(Vector2 screen) =>
            RectTransformUtility.RectangleContainsScreenPoint(panel, screen, null) ||
            (SuggestionsOpen && RectTransformUtility.RectangleContainsScreenPoint(suggestBox, screen, null));

        public void Focus()
        {
            focusedAt = Time.frameCount;
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
            input.ActivateInputField();
        }

        public void Blur()
        {
            if (input.isFocused) input.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == input.gameObject) EventSystem.current.SetSelectedGameObject(null);
            focusedUntil = -1;
            reactivate = false;
            browseKind = -1;
            suggestBox.gameObject.SetActive(false);
        }

        string local;

        /// <summary>A line about the world on the map (in a real city: how many of its towers match), or null.</summary>
        public void SetLocal(string text)
        {
            if (text == local) return;
            local = text;
            seenVersion = -1; // lay the panel out again
        }

        /// <summary>For tests and the web check: type into the box as if from the keyboard.</summary>
        public void SetText(string text) => input.text = text; // raises OnTyped

        /// <summary>Takes the highlighted suggestion, as Enter does.</summary>
        public void AcceptSelected()
        {
            if (shown.Count > 0) Accept(shown[Mathf.Clamp(selected, 0, shown.Count - 1)]);
        }

        public void Select(int row)
        {
            if (shown.Count == 0) return;
            selected = (row % shown.Count + shown.Count) % shown.Count;
            PaintRows();
        }

        // ---------- every frame while the map is open ----------

        public void Tick()
        {
            if (input.isFocused) focusedUntil = Time.frameCount + 1;
            if (reactivate) { reactivate = false; Focus(); }
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb != null)
            {
                if (input.isFocused)
                {
                    if (kb.downArrowKey.wasPressedThisFrame) Select(selected + 1);
                    if (kb.upArrowKey.wasPressedThisFrame) Select(selected - 1);
                    if (kb.tabKey.wasPressedThisFrame) AcceptSelected();
                    if (kb.backspaceKey.wasPressedThisFrame && wasEmpty && input.text.Length == 0) filter.RemoveLast();
                }
                else if (!TakesKeys)
                {
                    if (kb.slashKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame) Focus();
                    else if (kb.backspaceKey.wasPressedThisFrame) filter.RemoveLast();
                    else if (kb.deleteKey.wasPressedThisFrame) filter.Clear();
                }
            }
            wasEmpty = input.text.Length == 0;

            // Gamepad search: RB lists a kind's biggest, languages first, then countries, cities and repos (RB again for the
            // next; after the repos it closes). Its D-pad then walks the list and X adds the one it's on.
            if (input.isFocused || (Browsing && !SuggestionsOpen)) browseKind = -1;
            if (pad != null && !input.isFocused && pad.rightShoulder.wasPressedThisFrame) Browse(browseKind + 1);
            if (pad != null && Browsing)
            {
                if (pad.dpad.down.wasPressedThisFrame) Select(selected + 1);
                if (pad.dpad.up.wasPressedThisFrame) Select(selected - 1);
                if (pad.buttonWest.wasPressedThisFrame && shown.Count > 0)
                {
                    int row = selected;
                    filter.Add(shown[Mathf.Clamp(row, 0, shown.Count - 1)].chip);
                    Browse(browseKind); // (what's taken leaves the list)
                    Select(row);
                }
            }
            // Gamepad: the D-pad walks the toggles, X flips the one it's on.
            else if (pad != null && toggles.Count > 0)
            {
                int move = pad.dpad.right.wasPressedThisFrame ? 1 : pad.dpad.left.wasPressedThisFrame ? -1 : 0;
                if (move != 0) padFocus = padFocus < 0 ? 0 : (padFocus + move + toggles.Count) % toggles.Count;
                if (pad.dpad.down.wasPressedThisFrame) padFocus = padFocus < 0 ? 0 : Vertical(1);
                if (pad.dpad.up.wasPressedThisFrame) padFocus = padFocus < 0 ? 0 : Vertical(-1);
                if (padFocus >= 0 && pad.buttonWest.wasPressedThisFrame) filter.Toggle(toggles[padFocus].chip);
            }

            if (filter.Version != seenVersion) Rebuild();
            // The suggestions stay while the box has the keyboard, or the pointer is on them (a click is landing).
            bool overRows = SuggestionsOpen && Mouse.current != null &&
                            RectTransformUtility.RectangleContainsScreenPoint(suggestBox, Mouse.current.position.ReadValue(), null);
            if (SuggestionsOpen && !input.isFocused && !overRows && !reactivate && !Browsing) suggestBox.gameObject.SetActive(false);
            PlaceFocusFrame();
        }

        int Vertical(int dir)
        {
            var at = toggles[padFocus].rt.anchoredPosition;
            int best = padFocus;
            float bestScore = float.MaxValue;
            for (int i = 0; i < toggles.Count; i++)
            {
                if (!toggles[i].rt.gameObject.activeSelf) continue;
                var p = toggles[i].rt.anchoredPosition;
                float dy = (at.y - p.y) * dir; // how far below (dir 1) or above (dir -1)
                if (dy < 1f) continue;
                float score = dy * 4f + Mathf.Abs(p.x - at.x);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        // A pad's list: the biggest of one kind (the way "language:" alone lists them when typed), or none past the last.
        void Browse(int kind)
        {
            browseKind = kind >= 0 && kind < BrowseKinds.Length ? kind : -1;
            shown.Clear();
            if (Browsing) shown.AddRange(filter.Suggest(BrowseKinds[browseKind], MaxRows));
            selected = 0;
            RefreshRows();
            if (Browsing && shown.Count == 0) browseKind = -1;
        }

        void PlaceFocusFrame()
        {
            bool on = padFocus >= 0 && padFocus < toggles.Count;
            focusFrame.gameObject.SetActive(on);
            if (!on) return;
            var t = toggles[padFocus].rt;
            focusFrame.rectTransform.anchoredPosition = t.anchoredPosition + new Vector2(-3f, 3f);
            focusFrame.rectTransform.sizeDelta = t.sizeDelta + new Vector2(6f, 6f);
            focusFrame.transform.SetSiblingIndex(Mathf.Max(0, t.GetSiblingIndex() - 1));
        }

        // ---------- typing ----------

        void OnTyped(string text)
        {
            if (text.IndexOf('\t') >= 0) { input.text = text.Replace("\t", ""); return; }
            // The / that opened the box isn't part of the search.
            if (text == "/" && Time.frameCount - focusedAt <= 2) { input.text = ""; return; }
            filter.SetLive(text);
            shown.Clear();
            if (text.Trim().Length > 0) shown.AddRange(filter.Suggest(text, MaxRows));
            selected = 0;
            RefreshRows();
        }

        void OnEndEdit(string text)
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                AcceptSelected();
                reactivate = true; // keep typing the next filter
            }
        }

        void Accept(MapFilter.Suggestion s)
        {
            filter.Add(s.chip);
            input.text = ""; // clears the live text and the suggestions
            reactivate = true;
        }

        // ---------- building and laying out ----------

        void Build()
        {
            var back = NewImage(root, "Filter", Back);
            back.raycastTarget = true; // clicks on the panel stay off the map
            panel = back.rectTransform;
            panel.anchoredPosition = new Vector2(32f, -140f);

            var field = NewImage(panel, "Search", FieldBack);
            field.raycastTarget = true;
            Place(field.rectTransform, Pad, -Pad, Width - 2f * Pad, FieldH);
            var text = NewText(field.transform, 20, Color.white);
            text.supportRichText = false;
            Stretch(text.rectTransform, 12f, 4f);
            var hint = NewText(field.transform, 19, Dim);
            hint.text = "Search repos, languages, cities   ( / )";
            hint.fontStyle = FontStyle.Italic;
            Stretch(hint.rectTransform, 12f, 4f);
            input = field.gameObject.AddComponent<InputField>();
            input.textComponent = text;
            input.placeholder = hint;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 60;
            input.customCaretColor = true;
            input.caretColor = Ink;
            input.selectionColor = new Color(0.3f, 0.8f, 0.45f, 0.45f);
            input.navigation = new Navigation { mode = Navigation.Mode.None };
            input.onValueChanged.AddListener(OnTyped);
            input.onEndEdit.AddListener(OnEndEdit);

            districtsTitle = NewText(panel, 14, Dim);
            districtsTitle.text = "DISTRICTS";
            citiesTitle = NewText(panel, 14, Dim);
            citiesTitle.text = "REAL CITIES  (their repos shift in)";
            countText = NewText(panel, 17, Ink);
            focusFrame = NewImage(panel, "Gamepad focus", new Color(1f, 0.84f, 0.36f, 0.95f));
            focusFrame.gameObject.SetActive(false);

            // Opaque: in linear color space even 3% of the bright toggles behind would show through the rows.
            var box = NewImage(root, "Suggestions", new Color(0.004f, 0.03f, 0.016f, 1f));
            box.raycastTarget = true;
            suggestBox = box.rectTransform;
            suggestBox.gameObject.SetActive(false);
        }

        void BuildToggles()
        {
            foreach (var v in toggles) Object.Destroy(v.rt.gameObject);
            toggles.Clear();
            foreach (var chip in filter.Quick(MapFilter.Kind.District)) toggles.Add(NewChip(chip, true, false));
            districtToggles = toggles.Count;
            foreach (var chip in filter.Quick(MapFilter.Kind.RealCity)) toggles.Add(NewChip(chip, true, false));
            togglesFor = filter.Total;
            padFocus = Mathf.Min(padFocus, toggles.Count - 1);
        }

        ChipView NewChip(MapFilter.Chip chip, bool dot, bool removable)
        {
            var v = new ChipView { chip = chip };
            v.back = NewImage(panel, removable ? "Filter chip" : "Toggle", Off);
            v.back.raycastTarget = true;
            v.rt = v.back.rectTransform;
            var button = v.back.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (removable) button.onClick.AddListener(() => filter.Remove(v.chip));
            else button.onClick.AddListener(() => filter.Toggle(v.chip));
            if (dot)
            {
                v.dot = NewImage(v.rt, "Dot", Color.white, dotSprite);
                Place(v.dot.rectTransform, 9f, -(ChipH - 10f) * 0.5f, 10f, 10f);
            }
            v.text = NewText(v.rt, 15, Ink);
            return v;
        }

        /// <summary>Lays the panel out again: the chips, the toggles' states and the count.</summary>
        void Rebuild()
        {
            seenVersion = filter.Version;
            if (togglesFor != filter.Total) BuildToggles();

            float y = -Pad - FieldH - 10f;
            var chips = filter.Chips;
            while (active.Count < chips.Count) active.Add(NewChip(default, false, true));
            for (int i = 0; i < active.Count; i++)
            {
                var v = active[i];
                bool on = i < chips.Count;
                v.rt.gameObject.SetActive(on);
                if (!on) continue;
                v.chip = chips[i];
                v.text.text = $"{v.chip.Qualifier}:<b>{v.chip.name}</b>   <color=#9fb8a8>×</color>";
                var c = v.chip.kind == MapFilter.Kind.RealCity || v.chip.kind == MapFilter.Kind.City || v.chip.kind == MapFilter.Kind.Country
                    ? CityColor : filter.ColorOf(v.chip);
                v.back.color = new Color(c.r * 0.32f, c.g * 0.32f, c.b * 0.32f, 0.96f);
                v.text.color = Color.white;
            }
            y = Flow(active, 0, chips.Count, y);

            Place(districtsTitle.rectTransform, Pad, y - 2f, 300f, 18f);
            y -= 22f;
            for (int i = 0; i < districtToggles; i++) Paint(toggles[i], filter.ColorOf(toggles[i].chip));
            y = Flow(toggles, 0, districtToggles, y);
            bool cities = toggles.Count > districtToggles;
            citiesTitle.gameObject.SetActive(cities);
            if (cities)
            {
                Place(citiesTitle.rectTransform, Pad, y - 2f, 400f, 18f);
                y -= 22f;
                for (int i = districtToggles; i < toggles.Count; i++) Paint(toggles[i], CityColor);
                y = Flow(toggles, districtToggles, toggles.Count, y);
            }

            int lines = 2;
            if (filter.Active)
            {
                string text = $"<b>{filter.Count:N0}</b> of {filter.Total:N0} repos match";
                lines = 1;
                if (local != null) { text += $"\n<b>{local}</b>"; lines++; }
                if (chips.Count > 0) { text += "\n<size=14><color=#86a594>Backspace  drop the last filter     Del  clear them all</color></size>"; lines++; }
                countText.text = text;
            }
            else countText.text = $"All {filter.Total:N0} repos.  Pick a district or a city,\nor type a language, a city or a repo.";
            Place(countText.rectTransform, Pad, y - 2f, Width - 2f * Pad, lines * 21f);
            y -= lines * 21f + 10f;
            panel.sizeDelta = new Vector2(Width, -y + Pad - 6f);
        }

        void Paint(ChipView v, Color color)
        {
            bool on = filter.Has(v.chip);
            v.text.text = v.chip.name;
            v.back.color = on ? new Color(color.r * 0.42f, color.g * 0.42f, color.b * 0.42f, 0.97f) : Off;
            v.text.color = on ? Color.white : new Color(Ink.r * 0.85f, Ink.g * 0.85f, Ink.b * 0.85f);
            if (v.dot != null) v.dot.color = color;
        }

        // Left to right, wrapping at the panel's edge. Returns the y under the last line.
        float Flow(List<ChipView> items, int from, int to, float y)
        {
            if (to <= from) return y;
            float x = Pad;
            for (int i = from; i < to; i++)
            {
                var v = items[i];
                float textX = v.dot != null ? 24f : 10f;
                float w = Mathf.Ceil(v.text.preferredWidth) + textX + 10f;
                if (x + w > Width - Pad && x > Pad) { x = Pad; y -= ChipH + Gap; }
                Place(v.rt, x, y, w, ChipH);
                Place(v.text.rectTransform, textX, 0f, w - textX, ChipH);
                x += w + Gap;
            }
            return y - ChipH - Gap - 4f;
        }

        void RefreshRows()
        {
            bool open = shown.Count > 0;
            suggestBox.gameObject.SetActive(open);
            if (!open) return;
            suggestBox.SetAsLastSibling();
            var at = panel.anchoredPosition + new Vector2(Pad, -Pad - FieldH - 2f);
            Place(suggestBox, at.x, at.y, Width - 2f * Pad + 120f, shown.Count * RowH + 8f);
            for (int i = 0; i < shown.Count; i++)
            {
                var row = GetRow(i);
                var s = shown[i];
                row.rt.gameObject.SetActive(true);
                Place(row.rt, 4f, -4f - i * RowH, suggestBox.sizeDelta.x - 8f, RowH);
                row.dot.color = s.chip.kind == MapFilter.Kind.City || s.chip.kind == MapFilter.Kind.Country || s.chip.kind == MapFilter.Kind.RealCity
                    ? CityColor : s.color;
                row.text.text = $"<color=#86a594>{s.chip.Qualifier}:</color>{(s.typo ? "<i>" : "")}{s.text}{(s.typo ? "</i>" : "")}";
                row.detail.text = s.typo ? $"<i>did you mean it?</i>   {s.detail}" : s.detail;
            }
            for (int i = shown.Count; i < rows.Count; i++) rows[i].rt.gameObject.SetActive(false);
            PaintRows();
        }

        void PaintRows()
        {
            for (int i = 0; i < shown.Count && i < rows.Count; i++)
                rows[i].back.color = i == selected ? Selected : new Color(0f, 0f, 0f, 0f);
        }

        Row GetRow(int i)
        {
            while (rows.Count <= i)
            {
                int index = rows.Count;
                var row = new Row { back = NewImage(suggestBox, "Suggestion", new Color(0f, 0f, 0f, 0f)) };
                row.back.raycastTarget = true;
                row.rt = row.back.rectTransform;
                var button = row.back.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(() => { if (index < shown.Count) Accept(shown[index]); });
                row.dot = NewImage(row.rt, "Dot", Color.white, dotSprite);
                Place(row.dot.rectTransform, 10f, -(RowH - 10f) * 0.5f, 10f, 10f);
                row.text = NewText(row.rt, 17, Ink);
                Place(row.text.rectTransform, 28f, 0f, 380f, RowH);
                row.detail = NewText(row.rt, 15, Dim, TextAnchor.MiddleRight);
                row.detail.rectTransform.anchorMin = row.detail.rectTransform.anchorMax = new Vector2(1f, 1f);
                row.detail.rectTransform.pivot = new Vector2(1f, 1f);
                row.detail.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
                row.detail.rectTransform.sizeDelta = new Vector2(220f, RowH);
                rows.Add(row);
            }
            return rows[i];
        }

        // ---------- uGUI helpers (top-left anchored, y down) ----------

        Image NewImage(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            return image;
        }

        Text NewText(Transform parent, int size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = alignment;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            return t;
        }

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void Stretch(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
