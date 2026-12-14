using Alchemy.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Alchemy.Editor
{
    /// <summary>
    /// Builds the save-pages spellbook in the MainMenu scene by copying the Settings book (same cover, pages,
    /// fonts and row styles), saves it as the SaveBook prefab, turns the main menu's Spell Practice entry into
    /// Continue, and nests the prefab in the pause menu behind a Save Game entry. Safe to re-run.
    /// </summary>
    public static class SaveBookBuilder
    {
        private const string ArtDir = "Assets/Art/assets_for_menu/";
        private const string HeartPath = ArtDir + "heart_pixel.png";
        private const string PrefabPath = "Assets/Prefabs/SaveBook.prefab";
        private const string PausePrefabPath = "Assets/Prefabs/PauseCanvas.prefab";

        private static readonly Color Ink = Hex("3B2A4A");
        private static readonly Color Muted = Hex("5B4A6A");
        private static readonly Color Red = Hex("9C2F3C");
        private static readonly Color Cream = Hex("FBF3D6");
        private static readonly Color Leather = Hex("6B4A2B");

        [MenuItem("Tools/Main Menu/Build Save Book")]
        public static void Build()
        {
            var canvas = GameObject.Find("Canvas");
            if (canvas == null)
            {
                Debug.LogError("SaveBookBuilder: open the MainMenu scene first.");
                return;
            }

            Sprite heart = EnsureHeartSprite();
            Transform settings = canvas.transform.Find("SettingsBook");
            Transform old = canvas.transform.Find("SaveBook");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            var bookGo = Object.Instantiate(settings.gameObject, canvas.transform);
            bookGo.name = "SaveBook";
            bookGo.transform.SetSiblingIndex(settings.GetSiblingIndex() + 1);
            Undo.RegisterCreatedObjectUndo(bookGo, "Build Save Book");
            Object.DestroyImmediate(bookGo.GetComponent<SettingsController>());
            var ctrl = bookGo.AddComponent<SaveBookController>();

            Transform root = bookGo.transform.Find("Root");
            Transform book = root.Find("Book");
            Transform soundPage = book.Find("SoundPage");

            // Templates from the settings pages.
            Transform restoreTpl = soundPage.Find("RestoreButton");
            Transform headerTpl = soundPage.Find("SoundHeader");

            Text(book, "Eyebrow").text = "- CONTINUE -";
            Text(book, "Title").text = "SAVED PAGES";
            Text(book, "PageIII").text = "v";
            Text(book, "PageIV").text = "vi";
            Rect(book.Find("Bookmark"), 1030, 48, 38, 150);
            Object.DestroyImmediate(book.Find("ControlsTab").gameObject);

            // Left page: three slot rows made from the Sound tab.
            Transform row0 = book.Find("SoundTab");
            row0.name = "Slot1";
            Rect(row0, 210, 240, 380, 84);
            var hlg = row0.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 0, 24);
            var label0 = Text(row0, "Label");
            label0.fontSize = 28;
            label0.richText = true;
            label0.textWrappingMode = TextWrappingModes.NoWrap;
            label0.overflowMode = TextOverflowModes.Ellipsis;

            var sub = Object.Instantiate(Text(book, "PageIII").gameObject, row0).GetComponent<TMP_Text>();
            sub.name = "Sub";
            sub.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var subRt = sub.rectTransform;
            subRt.anchorMin = subRt.anchorMax = Vector2.zero;
            subRt.pivot = Vector2.zero;
            subRt.anchoredPosition = new Vector2(16, 10);
            subRt.sizeDelta = new Vector2(320, 22);
            sub.fontSize = 17;
            sub.alignment = TextAlignmentOptions.Left;
            sub.color = Muted;
            sub.text = "Begin a new grimoire";

            var rows = new Transform[3];
            rows[0] = row0;
            for (int i = 1; i < 3; i++)
            {
                rows[i] = Object.Instantiate(row0.gameObject, book).transform;
                rows[i].name = "Slot" + (i + 1);
                rows[i].SetSiblingIndex(row0.GetSiblingIndex() + i);
                Rect(rows[i], 210, 240 + i * 96, 380, 84);
            }

            Transform back = book.Find("BackButton");
            Rect(back, 210, 556, 380, 44);
            Text(back, "Label").fontSize = 24;

            // Right page.
            var pageLabel = Clone(headerTpl, book, "PageLabel").GetComponent<TMP_Text>();
            Rect(pageLabel.transform, 696, 104, 368, 26);
            pageLabel.text = "PAGE I";

            Transform filled = Group(book, "Filled");
            var nameText = Clone(book.Find("Title"), filled, "Name").GetComponent<TMP_Text>();
            Rect(nameText.transform, 696, 132, 328, 54);
            nameText.fontSize = 44;
            nameText.alignment = TextAlignmentOptions.Left;
            nameText.textWrappingMode = TextWrappingModes.NoWrap;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            nameText.text = "Ember Grove";

            var school = Clone(book.Find("Eyebrow"), filled, "School").GetComponent<TMP_Text>();
            Rect(school.transform, 696, 190, 368, 26);
            school.fontSize = 20;
            school.alignment = TextAlignmentOptions.Left;
            school.text = "Fire grimoire";

            string[] statNames = { "Wave", "Coins", "Time played", "Last saved" };
            var values = new TMP_Text[4];
            for (int i = 0; i < 4; i++) values[i] = StatRow(back, filled, statNames[i], 226 + i * 40);

            var hearts = new Image[5];
            for (int i = 0; i < 5; i++)
            {
                hearts[i] = NewImage("Heart" + (i + 1), filled, heart, Hex("B8434F"));
                Rect(hearts[i].transform, 696 + i * 36, 394, 28, 24);
            }

            Transform empty = Group(book, "Empty");
            var blank = Clone(nameText.transform, empty, "Name").GetComponent<TMP_Text>();
            blank.text = "Blank page";
            var body = Clone(book.Find("PageIII"), empty, "Body").GetComponent<TMP_Text>();
            Rect(body.transform, 696, 196, 368, 90);
            body.fontSize = 22;
            body.alignment = TextAlignmentOptions.TopLeft;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.text = "No grimoire is written here yet. Start a new run from wave 1.";
            var mark = NewImage("Rune", empty, Load("rune_air"), new Color(0.72f, 0.26f, 0.31f, 0.45f));
            Rect(mark.transform, 820, 300, 120, 120);

            // Save mode: "SAVE AS" name field above the primary button.
            Transform nameGroup = Group(book, "NameGroup");
            var caption = Clone(pageLabel.transform, nameGroup, "Caption").GetComponent<TMP_Text>();
            Rect(caption.transform, 696, 428, 368, 18);
            caption.fontSize = 16;
            caption.text = "SAVE AS";
            TMP_InputField nameInput = NameField(nameGroup, nameText, 696, 446, 368, 40);
            nameGroup.gameObject.SetActive(false);

            Transform actions = Group(book, "Actions");
            Button primary = RedButton(restoreTpl, actions, "Primary", "Continue", 696, 500, 368, 56, 26);

            var tearText = Clone(book.Find("PageIII"), actions, "TearOut").GetComponent<TMP_Text>();
            Rect(tearText.transform, 696, 566, 368, 34);
            tearText.fontSize = 20;
            tearText.color = Red;
            tearText.fontStyle = FontStyles.Underline;
            tearText.text = "Tear out this page";
            tearText.raycastTarget = true;
            var tear = tearText.gameObject.AddComponent<Button>();
            tear.targetGraphic = tearText;

            Transform confirm = Group(book, "Confirm");
            var confirmText = Clone(book.Find("Eyebrow"), confirm, "Question").GetComponent<TMP_Text>();
            Rect(confirmText.transform, 696, 466, 368, 62);
            confirmText.fontSize = 22;
            confirmText.alignment = TextAlignmentOptions.BottomLeft;
            confirmText.textWrappingMode = TextWrappingModes.Normal;
            confirmText.text = "Tear out Ember Grove?\nThis cannot be undone.";
            Button confirmTear = RedButton(restoreTpl, confirm, "TearOutButton", "Tear out", 696, 540, 176, 52, 22);
            Button keep = RedButton(restoreTpl, confirm, "KeepButton", "Keep", 888, 540, 176, 52, 22);
            keep.GetComponent<Image>().color = Leather;
            keep.transform.Find("Label").GetComponent<TMP_Text>().color = Ink;
            SetColors(keep, Cream, Hex("FFFBEA"), Hex("E8D9B0"));
            confirm.gameObject.SetActive(false);
            empty.gameObject.SetActive(false);

            Object.DestroyImmediate(soundPage.gameObject);
            Object.DestroyImmediate(book.Find("ControlsPage").gameObject);

            // Wire the controller.
            var so = new SerializedObject(ctrl);
            so.FindProperty("root").objectReferenceValue = root.gameObject;
            so.FindProperty("eyebrow").objectReferenceValue = Text(book, "Eyebrow");
            so.FindProperty("backLabel").objectReferenceValue = Text(back, "Label");
            so.FindProperty("confirmTearLabel").objectReferenceValue = Text(confirmTear.transform, "Label");
            var rowsProp = so.FindProperty("rows");
            rowsProp.arraySize = 3;
            for (int i = 0; i < 3; i++)
            {
                var r = rowsProp.GetArrayElementAtIndex(i);
                r.FindPropertyRelative("button").objectReferenceValue = rows[i].GetComponent<Button>();
                r.FindPropertyRelative("label").objectReferenceValue = Text(rows[i], "Label");
                r.FindPropertyRelative("sub").objectReferenceValue = Text(rows[i], "Sub");
                r.FindPropertyRelative("icon").objectReferenceValue = rows[i].Find("Icon").GetComponent<Image>();
                r.FindPropertyRelative("underline").objectReferenceValue = rows[i].Find("Underline").gameObject;
            }
            so.FindProperty("backButton").objectReferenceValue = back.GetComponent<Button>();
            (string id, string school, string hex)[] runes =
            {
                ("fire", "Fire grimoire", "B5361A"), ("water", "Water grimoire", "1F6F94"),
                ("earth", "Earth grimoire", "6B4A1F"), ("air", "Air grimoire", "5A45B8"),
                ("lightning", "Lightning grimoire", "9A6B12"), ("darkness", "Darkness grimoire", "3B2A4A")
            };
            var runesProp = so.FindProperty("runes");
            runesProp.arraySize = runes.Length;
            for (int i = 0; i < runes.Length; i++)
            {
                var r = runesProp.GetArrayElementAtIndex(i);
                r.FindPropertyRelative("spellId").stringValue = runes[i].id;
                r.FindPropertyRelative("school").stringValue = runes[i].school;
                r.FindPropertyRelative("sprite").objectReferenceValue = Load("rune_" + runes[i].id);
                r.FindPropertyRelative("color").colorValue = Hex(runes[i].hex);
            }
            so.FindProperty("emptyRune").objectReferenceValue = Load("rune_air");
            so.FindProperty("pageLabel").objectReferenceValue = pageLabel;
            so.FindProperty("filledGroup").objectReferenceValue = filled.gameObject;
            so.FindProperty("nameText").objectReferenceValue = nameText;
            so.FindProperty("schoolText").objectReferenceValue = school;
            so.FindProperty("waveValue").objectReferenceValue = values[0];
            so.FindProperty("coinsValue").objectReferenceValue = values[1];
            so.FindProperty("timeValue").objectReferenceValue = values[2];
            so.FindProperty("savedValue").objectReferenceValue = values[3];
            var heartsProp = so.FindProperty("hearts");
            heartsProp.arraySize = hearts.Length;
            for (int i = 0; i < hearts.Length; i++) heartsProp.GetArrayElementAtIndex(i).objectReferenceValue = hearts[i];
            so.FindProperty("emptyGroup").objectReferenceValue = empty.gameObject;
            so.FindProperty("nameGroup").objectReferenceValue = nameGroup.gameObject;
            so.FindProperty("nameInput").objectReferenceValue = nameInput;
            so.FindProperty("nameCaption").objectReferenceValue = caption;
            so.FindProperty("actionsGroup").objectReferenceValue = actions.gameObject;
            so.FindProperty("primaryButton").objectReferenceValue = primary;
            so.FindProperty("primaryLabel").objectReferenceValue = Text(primary.transform, "Label");
            so.FindProperty("tearButton").objectReferenceValue = tear;
            so.FindProperty("confirmGroup").objectReferenceValue = confirm.gameObject;
            so.FindProperty("confirmText").objectReferenceValue = confirmText;
            so.FindProperty("confirmTearButton").objectReferenceValue = confirmTear;
            so.FindProperty("confirmKeepButton").objectReferenceValue = keep;
            so.ApplyModifiedPropertiesWithoutUndo();

            ConvertSpellPracticeToContinue(canvas);

            root.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAssetAndConnect(bookGo, PrefabPath, InteractionMode.AutomatedAction);
            EditorSceneManager.MarkSceneDirty(canvas.scene);
            AddToPauseMenu();
            Debug.Log("SaveBookBuilder: Save book built.");
        }

        /// <summary>Nests the SaveBook prefab in PauseCanvas and adds a Save Game entry under Resume that opens it.</summary>
        [MenuItem("Tools/Main Menu/Add Save Book To Pause Menu")]
        public static void AddToPauseMenu()
        {
            var bookPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (bookPrefab == null)
            {
                Debug.LogError("SaveBookBuilder: build the save book first.");
                return;
            }

            GameObject pause = PrefabUtility.LoadPrefabContents(PausePrefabPath);
            try
            {
                var ctrl = pause.GetComponentInChildren<PauseMenuController>(true);
                Transform pauseRoot = pause.transform.Find("Root");
                Transform page = pauseRoot.Find("Book/MainPage");

                Transform oldBook = pause.transform.Find("SaveBook");
                if (oldBook != null) Object.DestroyImmediate(oldBook.gameObject);
                var saveBook = (GameObject)PrefabUtility.InstantiatePrefab(bookPrefab, pause.transform);
                saveBook.transform.SetSiblingIndex(pauseRoot.GetSiblingIndex() + 1);
                Transform overlay = saveBook.transform.Find("Root");
                overlay.GetComponent<Image>().color = Color.clear;
                overlay.Find("Book/Floor").gameObject.SetActive(false);

                Transform oldButton = page.Find("SaveButton");
                if (oldButton != null) Object.DestroyImmediate(oldButton.gameObject);
                Transform save = Object.Instantiate(page.Find("OptionsButton").gameObject, page).transform;
                save.name = "SaveButton";
                save.SetSiblingIndex(page.Find("ResumeButton").GetSiblingIndex() + 1);
                Text(save, "Label").text = "Save Game";
                var icon = save.Find("Icon").GetComponent<Image>();
                icon.sprite = Load("rune_lightning");
                icon.color = Hex("A37400");
                var button = save.GetComponent<Button>();
                while (button.onClick.GetPersistentEventCount() > 0) UnityEventTools.RemovePersistentListener(button.onClick, 0);
                UnityEventTools.AddVoidPersistentListener(button.onClick, ctrl.SaveGame);

                // Five entries above the dotted path: slightly shorter rows.
                string[] order = { "ResumeButton", "SaveButton", "OptionsButton", "Main MenuButton", "QuitButton" };
                for (int i = 0; i < order.Length; i++)
                {
                    var rt = (RectTransform)page.Find(order[i]);
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(146 + i * 72));
                    rt.sizeDelta = new Vector2(rt.sizeDelta.x, 64);
                }

                var so = new SerializedObject(ctrl);
                so.FindProperty("saveBook").objectReferenceValue = saveBook.GetComponent<SaveBookController>();
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(pause, PausePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(pause);
            }
        }

        private static void ConvertSpellPracticeToContinue(GameObject canvas)
        {
            Transform entry = canvas.transform.Find("Spell PracticeButton") ?? canvas.transform.Find("ContinueButton");
            var menu = canvas.GetComponent<MainMenuController>();
            if (entry == null || menu == null) return;

            entry.name = "ContinueButton";
            Text(entry, "Label").text = "Continue";
            var button = entry.GetComponent<Button>();
            Undo.RecordObject(button, "Continue button");
            while (button.onClick.GetPersistentEventCount() > 0) UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddVoidPersistentListener(button.onClick, menu.Continue);
            EditorUtility.SetDirty(button);
        }

        /// <summary>"Label ....... value" row built from a menu row (label, dotted leader, icon swapped for a value).</summary>
        private static TMP_Text StatRow(Transform rowTpl, Transform parent, string name, float y)
        {
            Transform row = Clone(rowTpl, parent, name.Replace(" ", "") + "Row");
            Rect(row, 696, y, 368, 40);
            Object.DestroyImmediate(row.GetComponent<Button>());
            row.GetComponent<Image>().color = Color.clear;
            row.GetComponent<Image>().raycastTarget = false;
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(0, 0, 0, 0);
            Object.DestroyImmediate(row.Find("Underline").gameObject);
            Object.DestroyImmediate(row.Find("Icon").gameObject);

            var label = Text(row, "Label");
            label.fontSize = 24;
            label.text = name;
            var value = Object.Instantiate(label.gameObject, row).GetComponent<TMP_Text>();
            value.name = "Value";
            value.alignment = TextAlignmentOptions.Right;
            value.text = "0";
            return value;
        }

        /// <summary>A single-line pixel-font input on a faint tint with a dotted underline, like a line written in the book.</summary>
        private static TMP_InputField NameField(Transform parent, TMP_Text fontFrom, float x, float y, float w, float h)
        {
            var go = new GameObject("NameInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            Rect(go.transform, x, y, w, h);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.72f, 0.26f, 0.31f, 0.08f);

            var underline = NewImage("Underline", go.transform, Load("dot_leader"), Hex("8A7A6A"));
            underline.type = Image.Type.Tiled;
            underline.preserveAspect = false;
            var ul = underline.rectTransform;
            ul.anchorMin = new Vector2(0f, 0f);
            ul.anchorMax = new Vector2(1f, 0f);
            ul.pivot = new Vector2(0.5f, 0f);
            ul.anchoredPosition = Vector2.zero;
            ul.sizeDelta = new Vector2(0f, 3f);

            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            var art = (RectTransform)area.transform;
            art.anchorMin = Vector2.zero;
            art.anchorMax = Vector2.one;
            art.offsetMin = new Vector2(10f, 4f);
            art.offsetMax = new Vector2(-10f, -2f);

            TMP_Text Line(string name, string text, Color color)
            {
                var t = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                t.transform.SetParent(area.transform, false);
                var rt = t.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                t.font = fontFrom.font;
                t.fontSharedMaterial = fontFrom.fontSharedMaterial;
                t.fontSize = 28;
                t.color = color;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.text = text;
                return t;
            }

            TMP_Text placeholder = Line("Placeholder", "Name this page", new Color(0.54f, 0.48f, 0.42f, 0.8f));
            placeholder.fontStyle = FontStyles.Italic;
            TMP_Text text = Line("Text", "", Ink);

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = art;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.fontAsset = fontFrom.font;
            input.pointSize = 28;
            input.characterLimit = 18;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = TMP_InputField.ContentType.Standard;
            input.caretColor = Ink;
            input.customCaretColor = true;
            input.caretWidth = 3;
            input.selectionColor = new Color(0.72f, 0.26f, 0.31f, 0.3f);
            input.targetGraphic = bg;
            ColorBlock c = input.colors;
            // Tint multiplies the faint background: x1 idle, x1.6 hovered, x2 while typing.
            c.normalColor = new Color(1f, 1f, 1f, 0.5f);
            c.highlightedColor = new Color(1f, 1f, 1f, 0.8f);
            c.selectedColor = new Color(1f, 1f, 1f, 1f);
            c.colorMultiplier = 2f;
            input.colors = c;
            return input;
        }

        private static Button RedButton(Transform tpl, Transform parent, string name, string text, float x, float y, float w, float h, float size)
        {
            Transform t = Clone(tpl, parent, name);
            Rect(t, x, y, w, h);
            Rect(t.Find("Fill"), 4, 4, w - 8, h - 8);
            var label = Text(t, "Label");
            Rect(label.transform, 0, 0, w, h);
            label.text = text;
            label.fontSize = size;
            return t.GetComponent<Button>();
        }

        private static void SetColors(Button b, Color normal, Color highlighted, Color pressed)
        {
            ColorBlock c = b.colors;
            c.normalColor = normal;
            c.selectedColor = normal;
            c.highlightedColor = highlighted;
            c.pressedColor = pressed;
            c.colorMultiplier = 1f;
            b.colors = c;
            if (b.targetGraphic != null && b.targetGraphic.name == "Fill") b.targetGraphic.color = Color.white;
        }

        private static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Rect(go.transform, 0, 0, 1280, 720);
            return go.transform;
        }

        private static Transform Clone(Transform src, Transform parent, string name)
        {
            var go = Object.Instantiate(src.gameObject, parent);
            go.name = name;
            go.SetActive(true);
            return go.transform;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }

        private static TMP_Text Text(Transform parent, string child) => parent.Find(child).GetComponent<TMP_Text>();

        /// <summary>Places a rect in the book's 1280x720 top-left space.</summary>
        private static void Rect(Transform t, float x, float y, float w, float h)
        {
            var rt = (RectTransform)t;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static Sprite Load(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + name + ".png");

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }

        /// <summary>A 7x6 pixel heart drawn at 4x, white so it can be tinted.</summary>
        private static Sprite EnsureHeartSprite()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(HeartPath);
            if (existing != null) return existing;

            string[] rows = { ".XX.XX.", "XXXXXXX", "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };
            const int k = 4;
            var tex = new Texture2D(7 * k, 6 * k, TextureFormat.RGBA32, false);
            for (int y = 0; y < 6 * k; y++)
                for (int x = 0; x < 7 * k; x++)
                {
                    bool on = rows[5 - y / k][x / k] == 'X';
                    tex.SetPixel(x, y, on ? Color.white : new Color(1f, 1f, 1f, 0f));
                }
            tex.Apply();
            System.IO.File.WriteAllBytes(HeartPath, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(HeartPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(HeartPath);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(HeartPath);
        }
    }
}
