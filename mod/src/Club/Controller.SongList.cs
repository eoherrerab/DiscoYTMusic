using System;
using System.Collections;
using System.Collections.Generic;
using I2.Loc;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>The YT MUSIC category in the song list: its button, the song slots, the header, the loading screen.</summary>
    internal sealed partial class Controller
    {
        private const int SlotsPerFrame = 12;
        private const float LoadMoreAt = 0.08f; // scroll position (0 = bottom) that asks for the next batch

        private SelectedButtonController ytButton;
        private GameObject ytSection;
        private Transform trackListRoot;
        private GameObject slotPrefab;
        private ScrollRect trackScroll;
        private GameObject loadingLine;

        private TMP_Text listHeader;
        private Localize listHeaderLoc;
        private string listHeaderOriginal;
        private Marquee listHeaderMarquee;
        private float listHeaderAlpha = 1f;

        private readonly List<GameObject> trackSlots = new List<GameObject>();
        private readonly Dictionary<string, SelectedButtonController> slotByVideo = new Dictionary<string, SelectedButtonController>();
        private string builtListId;
        private int builtCount;
        private int builtTracksVersion = -1;
        private Coroutine buildRoutine;
        private SelectedButtonController highlighted;
        private string highlightedId;
        private float nextSectionRefresh;

        /// <summary>Clones CUSTOM into "YT MUSIC" and its section into an (empty) song list with a loading line.</summary>
        private void BuildCategory(MusicPanel p)
        {
            var customSection = MusicPanelAccess.Get<GameObject>(p, "customSection");
            slotPrefab = MusicPanelAccess.Get<GameObject>(p, "songListItemPrefab");
            listHeader = MusicPanelAccess.Get<TMP_Text>(p, "SongsList");
            listHeaderLoc = listHeader != null ? listHeader.GetComponent<Localize>() : null;
            if (listHeader != null) listHeader.overflowMode = TextOverflowModes.Ellipsis;
            CreateListHeaderMarquee();

            // Category button
            var button = Instantiate(customButton.gameObject, customButton.transform.parent, false);
            button.name = Text.CategoryButton;
            button.transform.SetSiblingIndex(customButton.transform.GetSiblingIndex() + 1);
            Ui.StripLocalization(button);
            foreach (var t in button.GetComponentsInChildren<TMP_Text>(true)) Ui.SetFittingText(t, Text.CategoryButton);
            ytButton = button.GetComponent<SelectedButtonController>();
            ytButton.isBlockedforever = false;
            ytButton.ResetButton();
            ytButton.GetButton().onClick.AddListener(() => OnYtClicked());

            // Song list section
            ytSection = Instantiate(customSection, customSection.transform.parent, false);
            ytSection.name = "YouTube Music Section";
            ytSection.SetActive(false);
            trackListRoot = ytSection.transform.Find("Viewport/Middle panel");
            for (int i = trackListRoot.childCount - 1; i >= 0; i--) DestroyImmediate(trackListRoot.GetChild(i).gameObject);
            trackSlots.Clear();
            slotByVideo.Clear();
            highlighted = null;
            highlightedId = null;
            builtTracksVersion = -1;
            builtListId = null;
            builtCount = 0;
            if (buildRoutine != null)
            {
                StopCoroutine(buildRoutine);
                buildRoutine = null;
            }
            loadingLine = CreateLoadingLine();

            trackScroll = ytSection.GetComponent<ScrollRect>();
            if (trackScroll != null)
            {
                trackScroll.onValueChanged.AddListener(pos =>
                {
                    if (ytMode && pos.y <= LoadMoreAt && buildRoutine == null) Plugin.Player.RequestMoreTracks();
                });
            }
            RefreshSection();
        }

        /// <summary>The header: playlist name on top, who it is credited to below; one bigger line otherwise.</summary>
        private void CreateListHeaderMarquee()
        {
            listHeaderMarquee = null;
            if (!(listHeader is TextMeshProUGUI header)) return;
            listHeaderAlpha = header.alpha;
            float height = header.rectTransform.rect.height;
            float full = Mathf.Min(header.enableAutoSizing ? header.fontSizeMax : header.fontSize, height * 0.7f);
            try
            {
                float pair = Mathf.Max(12f, Mathf.Min(full, height * 0.42f));
                listHeaderMarquee = Marquee.Create(header, pair, Mathf.Max(14f, full));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Scrolling list header unavailable: " + e.Message);
            }
        }

        private GameObject CreateLoadingLine()
        {
            var line = new GameObject("YT loading line", typeof(RectTransform)) { layer = trackListRoot.gameObject.layer };
            line.transform.SetParent(trackListRoot, false);
            float width = slotPrefab != null ? ((RectTransform)slotPrefab.transform).rect.width : 300f;
            if (width < 50f) width = 300f;
            var layout = line.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 40f;
            layout.minWidth = layout.preferredWidth = width; // as wide as a song slot, so the text is centred like them
            ((RectTransform)line.transform).sizeDelta = new Vector2(width, 40f);

            var text = line.AddComponent<TextMeshProUGUI>();
            TMP_Text style = title != null ? title : listHeader;
            text.font = style.font;
            text.fontSize = 18f;
            text.color = style.color;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.text = Text.LoadingTracks;
            line.SetActive(false);
            return line;
        }

        /// <summary>Adds slots for the songs not shown yet, a few per frame (rebuilds if the list was replaced).</summary>
        private IEnumerator BuildTracks(List<TrackInfo> tracks, string listId)
        {
            if (listId != builtListId || tracks.Count < builtCount)
            {
                foreach (var slot in trackSlots)
                    if (slot != null) Destroy(slot);
                trackSlots.Clear();
                slotByVideo.Clear();
                highlighted = null;
                highlightedId = null;
                builtCount = 0;
                builtListId = listId;
                if (trackScroll != null) trackScroll.verticalNormalizedPosition = 1f;
            }
            for (int i = builtCount; i < tracks.Count; i++)
            {
                if (trackListRoot == null) yield break;
                var track = tracks[i];
                var slot = Instantiate(slotPrefab, trackListRoot, false);
                slot.name = "YT song " + i;
                Ui.StripLocalization(slot);

                var songSlot = slot.GetComponent<SongSlot>();
                if (songSlot != null)
                {
                    string label = NameCleanup.Display(track.Title, track.Artist);
                    foreach (var name in songSlot.songNames)
                    {
                        name.text = label;
                        name.overflowMode = TextOverflowModes.Ellipsis;
                    }
                    foreach (var time in songSlot.songTimes) time.text = track.Duration;
                    SongTooltip.Attach(slot, songSlot.songNames.ToArray(), track);
                    if (track.Playable && !string.IsNullOrEmpty(track.VideoId))
                    {
                        var picked = track;
                        songSlot.setUpButton(() =>
                        {
                            OnTrackSelected(picked);
                            YtAudio.FlushForTrackChange();
                            Plugin.Player.PlayTrack(picked.VideoId);
                        });
                    }
                }
                if (!track.Playable)
                {
                    // Greyed out like on YouTube Music, and not clickable.
                    var group = slot.AddComponent<CanvasGroup>();
                    group.alpha = 0.35f;
                    group.interactable = false;
                    group.blocksRaycasts = false;
                }
                var slotButton = slot.GetComponent<SelectedButtonController>();
                if (slotButton != null && !string.IsNullOrEmpty(track.VideoId) && !slotByVideo.ContainsKey(track.VideoId))
                    slotByVideo[track.VideoId] = slotButton;

                trackSlots.Add(slot);
                builtCount = i + 1;
                if (loadingLine != null) loadingLine.transform.SetAsLastSibling();
                if (i % SlotsPerFrame == SlotsPerFrame - 1) yield return null;
            }
            highlightedId = null;
            buildRoutine = null;
            // Still at the bottom (short batch): ask for the next one right away.
            if (trackScroll != null && trackScroll.verticalNormalizedPosition <= LoadMoreAt && builtCount > 0)
                Plugin.Player.RequestMoreTracks();
        }

        /// <summary>Highlights the playing song in the list.</summary>
        private void UpdateHighlight(string videoId)
        {
            if (videoId == highlightedId) return;
            if (highlighted != null) highlighted.SelectOff();
            highlighted = null;
            highlightedId = videoId;
            if (!string.IsNullOrEmpty(videoId) && slotByVideo.TryGetValue(videoId, out var slot) && slot != null)
            {
                slot.SelectOn();
                highlighted = slot;
            }
        }

        /// <summary>Header, loading line and song slots, every half second while YT MUSIC is selected.</summary>
        private void RefreshSection()
        {
            var player = Plugin.Player;
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            bool open = pl.IsValid && player.LoadedId == pl.Id;
            bool named = open && player.PlaylistName.Length > 0;

            if (ytMode && listHeader != null)
            {
                string header = !pl.IsValid ? Text.NoPlaylistSet
                    : named ? player.PlaylistName
                    : player.Loading ? Text.LoadingTracks
                    : "YouTube Music";
                if (listHeader.text != header) listHeader.text = header;
                if (listHeaderMarquee != null)
                {
                    if (!listHeaderMarquee.gameObject.activeSelf)
                    {
                        listHeader.alpha = 0f;
                        listHeaderMarquee.gameObject.SetActive(true);
                    }
                    listHeaderMarquee.Set(header, named ? player.PlaylistOwner : "");
                }
            }

            if (loadingLine != null)
            {
                bool loading = ytMode && pl.IsValid && (player.FetchingTracks || player.Loading || buildRoutine != null
                    || (player.Running && player.Tracks.Count == 0 && player.LoadedId == pl.Id && !player.ListFailed));
                if (loadingLine.activeSelf != loading) loadingLine.SetActive(loading);
            }

            if (ytMode && player.TracksVersion != builtTracksVersion && trackListRoot != null)
            {
                builtTracksVersion = player.TracksVersion;
                if (buildRoutine != null) StopCoroutine(buildRoutine);
                buildRoutine = StartCoroutine(BuildTracks(player.Tracks, player.TracksListId));
            }
        }

        private void RestoreListHeader()
        {
            if (listHeader == null) return;
            if (listHeaderMarquee != null) listHeaderMarquee.gameObject.SetActive(false);
            listHeader.alpha = listHeaderAlpha;
            if (listHeaderLoc != null)
            {
                listHeaderLoc.enabled = true;
                listHeaderLoc.OnLocalize(Force: true);
            }
            else if (listHeaderOriginal != null)
            {
                listHeader.text = listHeaderOriginal;
            }
        }

        // ---------- Loading screen: wait for the first batch of songs ----------

        /// <summary>
        /// Called instead of the loading screen's "load the club now". When the club will open in YT MUSIC mode, keeps
        /// the loading screen up until the playlist is open and its first batch of songs is listed (30 s at most).
        /// </summary>
        internal bool HoldLoadingScreen()
        {
            if (!Plugin.Enabled.Value || Plugin.LastSource.Value != SourceYouTube) return false;
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            var player = Plugin.Player;
            if (!pl.IsValid || player.RuntimeMissing || player.SigningIn || HasFirstBatch(pl)) return false;
            StartCoroutine(PreloadThenEnterClub(pl));
            return true;
        }

        private static bool HasFirstBatch(PlaylistRef pl) =>
            Plugin.Player.TracksListId == pl.Id && Plugin.Player.Tracks.Count > 0;

        private IEnumerator PreloadThenEnterClub(PlaylistRef pl)
        {
            var player = Plugin.Player;
            float start = Time.unscaledTime;
            float readySince = -1f;
            if (!player.Ready || player.LoadedId != pl.Id)
            {
                if (!player.Running) player.Start();
                requestedId = pl.Id;
                player.Load(pl, startPaused: true); // silent until the club is on screen
            }
            Plugin.LogInfo("Loading screen held until the first songs of " + pl.Id + " are listed.");
            while (Time.unscaledTime - start < 30f)
            {
                bool ready = player.Ready && player.LoadedId == pl.Id;
                if (ready && readySince < 0f) readySince = Time.unscaledTime;
                bool done = HasFirstBatch(pl) || player.ListFailed || player.Failed || player.RuntimeMissing || player.SigningIn || player.Offline
                    || player.OpenProblem != YtPlayer.LoadProblem.None                                       // did not open
                    || (readySince >= 0f && !player.FetchingTracks && Time.unscaledTime - readySince > 5f); // list empty or not coming
                if (done) break;
                yield return null;
            }
            Plugin.LogInfo("Entering the club (" + (HasFirstBatch(pl) ? player.Tracks.Count + " songs listed" : "song list not ready")
                + ", waited " + (Time.unscaledTime - start).ToString("0.0") + " s).");
            GameManager.Instance.StartGame();
        }
    }
}
