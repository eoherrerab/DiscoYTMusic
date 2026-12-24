using System.Collections.Generic;
using Enums;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>
    /// "YT Music" tab of the game's Options menu, built from clones of the game's own rows and buttons.
    /// Like the game's settings, changes apply on Save (except Refresh, Sign in/out and the game's Default button).
    /// </summary>
    internal sealed partial class OptionsTab : MonoBehaviour
    {
        private static readonly Color ErrorColor = new Color(1f, 0.45f, 0.45f);
        // The tab's palette for states (texts carry no colors: they are set here).
        private const string Good = "#5BE08A";      // valid, installed, signed in
        private const string Bad = "#FF7373";       // not valid, not installed
        private const string Warning = "#FFB25B";   // not now: no connection, nothing playable, off by itself...
        private const string Faint = "#FFFFFFB3";   // second lines (when it was last checked)

        private OptionsPanel options;
        private BaseButtonController applyButton;
        private SelectedButtonController tabButton;
        private GameObject page;
        /// <summary>Where the rows go: the page's scrolling list (like General's controls), or the page itself.</summary>
        private Transform content;
        private const float ScrollGapAboveButtons = 14f;
        private ScrollRect scroll;

        /// <summary>
        /// Keeps the General page's own scroll view (the one its list of controls scrolls in) and empties it: the
        /// rows go in there, so the page scrolls like the game's when its messages make it taller than the window.
        /// Without it (a game update), the rows go straight on the page, as before.
        /// </summary>
        private void PrepareScrolling()
        {
            var view = page.transform.Find("Scroll View");
            var list = view != null ? view.Find("Viewport/Middle panel") : null;
            scroll = view != null ? view.GetComponent<ScrollRect>() : null;
            for (int i = page.transform.childCount - 1; i >= 0; i--)
            {
                var child = page.transform.GetChild(i);
                if (list == null || child != view) DestroyImmediate(child.gameObject);
            }
            if (list == null || scroll == null)
            {
                content = page.transform;
                scroll = null;
                Plugin.LogInfo("Options tab: no scroll view in the General page; rows placed on the page.");
                return;
            }
            for (int i = list.childCount - 1; i >= 0; i--) DestroyImmediate(list.GetChild(i).gameObject);
            content = list;
            // The view takes the whole page (General shares it with two rows above), down to just above the Close /
            // Default / Save buttons; its bar only shows when the rows do not fit.
            var pageRect = (RectTransform)page.transform;
            float height = pageRect.rect.height;
            try
            {
                var corners = new Vector3[4];
                ((RectTransform)applyButton.transform).GetWorldCorners(corners);
                float buttonsTop = pageRect.InverseTransformPoint(corners[1]).y;
                float room = pageRect.rect.yMax - buttonsTop - ScrollGapAboveButtons;
                if (room > height) height = room;
            }
            catch { }
            var element = view.GetComponent<LayoutElement>() ?? view.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = element.minHeight = height;
            var viewRect = (RectTransform)view;
            viewRect.sizeDelta = new Vector2(viewRect.sizeDelta.x, height);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        // Enabled
        private TMP_Text enabledLabel;
        private TMP_Text stateText;

        // Playlist / album
        private TMP_InputField linkInput;
        private TMP_Text badgeText;
        private const float LinkFieldWidth = 420f;
        private TMP_Text nameKeyLabel;
        private TMP_Text nameText;
        private Color nameColor;
        private TMP_Text authorLabel;
        private TMP_Text authorText;

        // Player
        private TMP_Text runtimeLabel;
        private BaseButtonController installButton;

        // Account
        private TMP_Text accountLabel;
        private TMP_Text accountState;
        private RectTransform accountBoxRect;
        private BaseButtonController signInButton;

        // Activity log
        private TMP_Text logEnabledLabel;
        private TMP_Text logFolderLabel;

        internal static void Attach(OptionsPanel op)
        {
            if (op.GetComponent<OptionsTab>() != null) return;
            op.gameObject.AddComponent<OptionsTab>().Build(op);
        }

        private T Field<T>(string name) where T : class => AccessTools.Field(typeof(OptionsPanel), name).GetValue(options) as T;

        private void Build(OptionsPanel op)
        {
            options = op;
            Controller.FollowGameLanguage();
            applyButton = Field<BaseButtonController>("applyButton");
            var generalButton = Field<SelectedButtonController>("generalButton");
            var generalPage = Field<GameObject>("generalPage");
            var graphicPage = Field<GameObject>("graphicPage");
            var soundPage = Field<GameObject>("soundPage");

            // Tab button, after "General".
            var tab = Instantiate(generalButton.gameObject, generalButton.transform.parent, false);
            tab.name = "Button menu - YT Music";
            Ui.StripLocalization(tab);
            foreach (var t in tab.GetComponentsInChildren<TMP_Text>(true)) BindFitting(t, () => Text.OptionsTab);
            tabButton = tab.GetComponent<SelectedButtonController>();
            tabButton.ResetButton();
            tabButton.GetButton().onClick.AddListener(Show);

            // Page: an emptied copy of the General page (keeps its layout component).
            page = Instantiate(generalPage, generalPage.transform.parent, false);
            page.name = "Section - YT Music";
            PrepareScrolling();
            page.SetActive(false);

            var variantRow = graphicPage.transform.Find("Slot - Main Option (1)").gameObject; // label + < value >
            var buttonRow = soundPage.transform.Find("Load My Music").gameObject;             // label + button
            var headerRow = generalPage.transform.Find("Slot - Controls")?.gameObject;       // section header

            BuildEnabledRow(variantRow);
            BuildPlaylistSection(headerRow, variantRow, buttonRow);
            BuildPlayerSection(headerRow, buttonRow);
            BuildAccountSection(headerRow, buttonRow);
            BuildLogSection(headerRow, variantRow, buttonRow);
            BuildDeviceRow(soundPage, buttonRow);

            applyButton.GetButton().onClick.AddListener(Save);
            // The game's own Default button resets every tab, so this one too.
            var gameDefault = Field<BaseButtonController>("defaultButton");
            if (gameDefault != null) gameDefault.GetButton().onClick.AddListener(ResetToDefaults);

            fontReference = generalButton.GetComponentInChildren<TMP_Text>(true);
            builtWithFont = fontReference != null ? fontReference.font : null;
            Text.Changed += OnLanguageChanged;
            LoadValues();
            Plugin.LogInfo("Options tab added (" + Ui.PathOf(page.transform) + ").");
        }

        /// <summary>Enabled: &lt; On / Off &gt;, and in the middle why the mod is off or paused (when it is).</summary>
        private void BuildEnabledRow(GameObject variantRow)
        {
            var row = NewRow(variantRow, "YT Enabled", () => Text.RowEnabled, 270f);
            var variants = row.GetComponentInChildren<OptionsVariants>(true);
            enabledLabel = variants.label;
            variants.LeftArrow.onClick.AddListener(ToggleEnabled);
            variants.RightArrow.onClick.AddListener(ToggleEnabled);
            var label = RowLabel(row);
            var slot = (RectTransform)row.transform.Find("NORMAL/Panel/Slot");
            stateText = CreateText(FlexBox("YT State Box", slot.parent, label, slot, endAtLeftEdge: true), label, -1f);
            stateText.richText = true;
            stateText.fontSize = Mathf.Max(14f, stateText.fontSize * 0.9f);
            stateText.enableWordWrapping = false;
            stateText.overflowMode = TextOverflowModes.Ellipsis;
            stateText.lineSpacing = 25f;
            TextTooltip.Attach(stateText);

        }

        /// <summary>Link [field] [Refresh] [Valid]; Info: Name ... Artist/Author ... (or a message).</summary>
        private void BuildPlaylistSection(GameObject headerRow, GameObject variantRow, GameObject buttonRow)
        {
            NewHeader(headerRow, () => Text.HeaderPlaylist);

            var row = NewRow(variantRow, "YT Link", () => Text.RowLink, 160f);
            var slot = (RectTransform)row.transform.Find("NORMAL/Panel/Slot");
            var fieldBackground = slot.GetComponentInChildren<Image>(true);
            var label = RowLabel(row);
            // 16 px from the row's right edge: the same margin as the row label has on the left.
            var box = FlexBox("YT Link Box", slot.parent, label, slot, spacing: 10f, extraRightInset: 16f);
            linkInput = CreateInput(box, fieldBackground, label);
            // A fixed width for the link (a longer one scrolls inside it), so the state fits after Refresh.
            var linkLayout = linkInput.GetComponent<LayoutElement>();
            linkLayout.flexibleWidth = 0f;
            linkLayout.preferredWidth = LinkFieldWidth;
            AddCompactButton(box, buttonRow, "Refresh Button", () => Text.RefreshButton, RefreshPlaylist);
            // The state as text, like the account's: "Valid  (last check: ...)".
            badgeText = CreateText(box, label, -1f);
            badgeText.alignment = TextAlignmentOptions.MidlineLeft;
            badgeText.enableWordWrapping = false;
            badgeText.overflowMode = TextOverflowModes.Ellipsis;
            badgeText.richText = true;
            badgeText.lineSpacing = 25f; // some air between the state and its date below
            TextTooltip.Attach(badgeText);
            linkInput.onValueChanged.AddListener(_ =>
            {
                transientStatus = null;
                lastEdit = Time.unscaledTime;
                RefreshStatus();
                UpdateSaveButton();
            });
            DestroyImmediate(slot.gameObject);

            row = NewRow(variantRow, "YT Name", () => Text.RowInfo, 160f);
            slot = (RectTransform)row.transform.Find("NORMAL/Panel/Slot");
            var infoBox = FlexBox("YT Name Box", slot.parent, label, slot);
            nameKeyLabel = SubLabel(infoBox, label, 80f, "");
            Bind(nameKeyLabel, () => Text.NameLabel);
            nameKeyLabel.margin = new Vector4(14f, 0f, 0f, 0f); // lines up with the link text
            nameText = CreateText(infoBox, label, -1f);
            nameText.margin = new Vector4(14f, 0f, 0f, 0f);
            nameText.richText = true;
            TextTooltip.Attach(nameText);
            authorLabel = SubLabel(infoBox, label, 90f, "");
            authorText = CreateText(infoBox, label, -1f);
            authorText.richText = false;
            authorText.enableWordWrapping = false;
            authorText.overflowMode = TextOverflowModes.Ellipsis;
            TextTooltip.Attach(authorText);
            nameColor = nameText.color;
            DestroyImmediate(slot.gameObject);
        }

        /// <summary>WebView2 runtime status, with Install when it is missing.</summary>
        private void BuildPlayerSection(GameObject headerRow, GameObject buttonRow)
        {
            NewHeader(headerRow, () => Text.HeaderPlayer);
            var row = NewRow(buttonRow, "YT WebView2", () => Text.RowWebView2, 760f, bind: false);
            row.SetActive(true);
            runtimeLabel = RowLabel(row);
            runtimeLabel.richText = true;
            installButton = row.GetComponentInChildren<BaseButtonController>(true);
            foreach (var t in installButton.GetComponentsInChildren<TMP_Text>(true)) BindFitting(t, () => Text.InstallButton);
            installButton.ResetButton();
            installButton.GetButton().onClick.AddListener(InstallWebView2);
        }

        /// <summary>Sign-in state and a single Sign in / Sign out button.</summary>
        private void BuildAccountSection(GameObject headerRow, GameObject buttonRow)
        {
            NewHeader(headerRow, () => Text.HeaderAccount);
            var row = NewRow(buttonRow, "YT Account", () => Text.RowAccount, 500f, bind: false);
            row.SetActive(true);
            accountLabel = RowLabel(row);
            signInButton = row.GetComponentInChildren<BaseButtonController>(true);
            // Like the link row: the label alone ("YouTube Music account:"), then the state on two lines (state, and
            // below it the last check), up to the button ("..." and the whole of it under the cursor).
            accountLabel.enableWordWrapping = false;
            var accountBox = FlexBox("YT Account Box", accountLabel.transform.parent, accountLabel, (RectTransform)signInButton.transform,
                endAtLeftEdge: true);
            accountBoxRect = accountBox;
            accountState = CreateText(accountBox, accountLabel, -1f);
            accountState.alignment = TextAlignmentOptions.MidlineLeft;
            accountState.enableWordWrapping = false;
            accountState.overflowMode = TextOverflowModes.Ellipsis;
            accountState.richText = true;
            accountState.lineSpacing = 25f;
            TextTooltip.Attach(accountState);
            foreach (var t in signInButton.GetComponentsInChildren<TMP_Text>(true)) Ui.SetFittingText(t, Text.SignInButton);
            signInButton.ResetButton();
            signInButton.GetButton().onClick.AddListener(() =>
            {
                if (showsSignedIn) SignOut();
                else SignIn();
            });
        }

        /// <summary>CSV log on/off, and its folder with Change / Default.</summary>
        private void BuildLogSection(GameObject headerRow, GameObject variantRow, GameObject buttonRow)
        {
            NewHeader(headerRow, () => Text.HeaderLog);
            var logRow = NewRow(variantRow, "YT Log Enabled", () => Text.RowLogEnabled, 820f);
            // Its text is long in some languages: at the row's usual size, cut with "..." and whole on hover,
            // like the mod's other long texts (not shrunk).
            var logLabel = RowLabel(logRow);
            logLabel.enableAutoSizing = false;
            logLabel.fontSize = logLabel.fontSizeMax;
            logLabel.enableWordWrapping = false;
            logLabel.overflowMode = TextOverflowModes.Ellipsis;
            TextTooltip.Attach(logLabel);
            var variants = logRow.GetComponentInChildren<OptionsVariants>(true);
            logEnabledLabel = variants.label;
            variants.LeftArrow.onClick.AddListener(ToggleLog);
            variants.RightArrow.onClick.AddListener(ToggleLog);

            var row = NewRow(buttonRow, "YT Log Folder", () => Text.RowLogFolder, 820f, bind: false);
            row.SetActive(true);
            logFolderLabel = RowLabel(row);
            logFolderLabel.richText = false;
            logFolderLabel.enableAutoSizing = false;
            logFolderLabel.enableWordWrapping = false;
            logFolderLabel.overflowMode = TextOverflowModes.Ellipsis;
            TextTooltip.Attach(logFolderLabel);

            // Compact buttons like Refresh, at the row's right end (16 px from the edge, 7 px top and bottom).
            var panel = row.transform.Find("NORMAL/Panel");
            DestroyImmediate(panel.Find("Slot").gameObject);
            var box = NewRect("YT Folder Buttons", panel);
            box.anchorMin = new Vector2(1f, 0f);
            box.anchorMax = new Vector2(1f, 1f);
            box.pivot = new Vector2(1f, 0.5f);
            box.sizeDelta = new Vector2(270f, -14f);
            box.anchoredPosition = new Vector2(-16f, 0f);
            var layout = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            AddCompactButton(box, buttonRow, "Change Folder Button", () => Text.ChangeFolderButton, PickLogFolder);
            AddCompactButton(box, buttonRow, "Default Folder Button", () => Text.DefaultFolderButton, DefaultLogFolder);
        }

        /// <summary>
        /// Sound tab (the game's own): "Output device" and the name of Windows' default output device, where YouTube
        /// Music plays. Right after the volume rows.
        /// </summary>
        private void BuildDeviceRow(GameObject soundPage, GameObject buttonRow)
        {
            // Where the game's rows end (the page may lay them out itself, or they may be placed by hand).
            float lowest = float.MaxValue, stride = float.MaxValue;
            var ys = new List<float>();
            foreach (Transform child in soundPage.transform)
                if (child is RectTransform crt) ys.Add(crt.anchoredPosition.y);
            ys.Sort();
            for (int i = 0; i < ys.Count; i++)
            {
                lowest = Mathf.Min(lowest, ys[i]);
                if (i > 0 && ys[i] - ys[i - 1] > 1f) stride = Mathf.Min(stride, ys[i] - ys[i - 1]);
            }
            bool laidOut = soundPage.GetComponent<LayoutGroup>() != null;

            var row = Instantiate(buttonRow, soundPage.transform, false);
            row.name = "YT Output Device";
            deviceRow = row;
            Ui.StripLocalization(row);
            row.SetActive(true);
            // Right after the volume sliders (General, Music, Effects); at the end if there are none.
            int afterSliders = -1;
            foreach (Transform child in soundPage.transform)
                if (child.gameObject != row && child.GetComponentInChildren<Slider>(true) != null) afterSliders = child.GetSiblingIndex();
            if (afterSliders >= 0) row.transform.SetSiblingIndex(afterSliders + 1);
            else row.transform.SetAsLastSibling();
            if (!laidOut && lowest < float.MaxValue)
            {
                var rt = (RectTransform)row.transform;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, lowest - (stride < float.MaxValue ? stride : 60f));
            }

            var label = RowLabel(row);
            BindFitting(label, () => Text.RowOutputDevice);
            label.fontSizeMin = Mathf.Min(14f, label.fontSize);
            ResizeKeepingEdge(label.rectTransform, 300f, keepLeft: true);
            var slot = (RectTransform)row.transform.Find("NORMAL/Panel/Slot");
            // Ends 16 px from the row's right edge: the same margin as the label has on the left.
            var box = FlexBox("YT Device Box", slot.parent, label, slot, extraRightInset: 16f);
            deviceText = CreateText(box, label, -1f);
            deviceText.fontSize = label.fontSize;
            deviceText.fontStyle = label.fontStyle;
            deviceText.characterSpacing = label.characterSpacing;
            deviceText.alignment = TextAlignmentOptions.MidlineRight;
            deviceText.enableWordWrapping = false;
            deviceText.overflowMode = TextOverflowModes.Ellipsis;
            TextTooltip.Attach(deviceText);
            deviceText.richText = false;
            DestroyImmediate(slot.gameObject);
            shownDevice = null;
            RefreshDevice();
            Plugin.LogInfo("Output device row added to the Sound tab (" + (laidOut ? "page layout" : "placed below the game's rows") + ").");
        }

        private GameObject deviceRow;
        private TMP_Text deviceText;
        private string shownDevice;
        private float nextDeviceRefresh;

        private void RefreshDevice()
        {
            if (deviceText == null) return;
            string text = !DefaultAudioDevice.Known ? "..." : DefaultAudioDevice.Name ?? Text.NoOutputDevice;
            if (text == shownDevice) return;
            shownDevice = text;
            deviceText.text = text;
        }

        // ---------- Showing the tab ----------

        private void Show()
        {
            options.ResetPageButtonsAndPages(); // Hide() runs from its postfix
            tabButton.SelectOn();
            page.SetActive(true);
            if (scroll != null) scroll.verticalNormalizedPosition = 1f; // from the top, like the game's pages
            PlaySound(Sounds.MainUISelectedButton);
            LoadValues();
            // The remembered sign-in state can be stale (it is only known while the player runs): check it now.
            var player = Plugin.Player;
            if (!player.LoggedIn.HasValue && !player.SigningIn && !player.CheckingAccount) player.CheckAccount();
        }

        internal void Hide()
        {
            if (tabButton != null) tabButton.ResetButton();
            if (page != null) page.SetActive(false);
        }

        private void OnEnable()
        {
            if (page != null) LoadValues(); // reopening Options discards unsaved edits, like the game's own settings
        }

        private void OnDestroy() => Text.Changed -= OnLanguageChanged;

        private void Update()
        {
            if (deviceText != null && Time.unscaledTime >= nextDeviceRefresh && deviceText.gameObject.activeInHierarchy)
            {
                nextDeviceRefresh = Time.unscaledTime + 0.5f;
                RefreshDevice();
            }
            if (page == null || !page.activeInHierarchy || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;
            TakePickedFolder();
            FinishRefresh();
            MaybeProbe();
            RefreshRuntime();
            RefreshEnabled();
            RefreshStatus();
            RefreshAccount();
            UpdateSaveButton();
        }

        private static void PlaySound(Sounds sound)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX(sound);
        }

    }
}
