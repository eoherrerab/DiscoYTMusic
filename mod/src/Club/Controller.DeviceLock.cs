using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>
    /// While the output device changes (see Controller.DeviceChange.cs) the music widget is locked and looks it: its
    /// buttons and volume bar turn grey and ignore clicks, the title says "Switching audio device...", and an open song
    /// list shows that message instead of its categories and songs. Everything comes back as it was afterwards.
    /// </summary>
    internal sealed partial class Controller
    {
        // ---------- Locked controls ----------

        private static readonly string[] LockedButtons =
        {
            "playPauseButton", "nextTrackButton", "previousTrackButton", "shuffleButton", "SongsListButton",
            "Chill", "Dance", "Techno", "CyberRock", "Rock", "PowerMetal", "Dubstep", "Trance", "Industrial", "Custom",
        };
        private static readonly string[] LockedSections =
        {
            "chillSection", "danceSection", "technoSection", "cyberRockSection", "rockSection", "powerMetalSection",
            "dubstepSection", "tranceSection", "industrialSection", "customSection",
        };

        private readonly List<GameObject> locks = new List<GameObject>();
        private MusicPanel locksFor;
        private bool controlsLocked;

        /// <summary>
        /// Invisible covers over the widget's buttons (play / pause, next, previous, shuffle, song list), the category
        /// buttons and the song lists: clicks land on them, so nothing happens meanwhile. A cover is a sibling placed
        /// on top of its button (a child would pass the click on to it) and a child of each song list section.
        /// </summary>
        private void SetControlsLocked(bool locked)
        {
            if (panel == null || locked == controlsLocked && locksFor == panel) return;
            if (locksFor != panel)
            {
                locks.Clear();
                coverTargets.Clear(); // the covers of an earlier club visit are gone with it
                locksFor = panel;
            }
            controlsLocked = locked;
            if (locked && locks.Count == 0) CreateLocks();
            ShowDeviceMessageInGameTitle(locked);
            SetControlsGreyed(locked);
            SetSongListReplaced(locked);
            foreach (var cover in locks)
            {
                if (cover == null) continue;
                if (locked) FitCover(cover);
                cover.SetActive(locked);
            }
        }

        private void CreateLocks()
        {
            foreach (string name in LockedButtons)
            {
                var button = MusicPanelAccess.Get<Component>(panel, name);
                if (button != null) locks.Add(CreateCover(button.transform, sibling: true));
            }
            if (ytButton != null) locks.Add(CreateCover(ytButton.transform, sibling: true));
            foreach (string name in LockedSections)
            {
                var section = MusicPanelAccess.Get<GameObject>(panel, name);
                if (section != null) locks.Add(CreateCover(section.transform, sibling: false));
            }
            if (ytSection != null) locks.Add(CreateCover(ytSection.transform, sibling: false));
        }

        /// <summary>The control a cover sits over (null for section covers, which simply fill their section).</summary>
        private readonly Dictionary<GameObject, RectTransform> coverTargets =
            new Dictionary<GameObject, RectTransform>();

        private GameObject CreateCover(Transform target, bool sibling)
        {
            var parent = sibling ? target.parent : target;
            var go = new GameObject("YT Device Lock", typeof(RectTransform)) { layer = target.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().ignoreLayout = true; // not part of any layout of the parent
            var image = go.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f); // invisible, still catches clicks
            image.raycastTarget = true;
            coverTargets[go] = sibling ? target as RectTransform : null;
            go.SetActive(false);
            return go;
        }

        private void FitCover(GameObject cover)
        {
            var rt = (RectTransform)cover.transform;
            coverTargets.TryGetValue(cover, out var target);
            if (target == null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                rt.SetAsLastSibling();
                return;
            }
            rt.anchorMin = target.anchorMin;
            rt.anchorMax = target.anchorMax;
            rt.pivot = target.pivot;
            rt.anchoredPosition = target.anchoredPosition;
            rt.sizeDelta = target.sizeDelta;
            rt.localRotation = target.localRotation;
            rt.localScale = target.localScale;
            rt.SetSiblingIndex(target.GetSiblingIndex() + 1);
        }

        // ---------- Look while locked ----------

        /// <summary>The grey of the game's disabled buttons (like CUSTOM without music of your own).</summary>
        private static readonly Color DisabledGrey = new Color(0.43f, 0.42f, 0.48f);

        /// <summary>The widget's buttons and volume bar, greyed while locked.</summary>
        private static readonly string[] GreyedControls =
            { "playPauseButton", "nextTrackButton", "previousTrackButton", "shuffleButton", "SongsListButton", "volumeSlider" };

        private struct GreyedGraphic
        {
            public Graphic Graphic;
            public Color Color;
            public Material Material; // null: the graphic's default
        }

        private readonly List<GreyedGraphic> greyed = new List<GreyedGraphic>();

        /// <summary>
        /// Paints every visible part of the controls grey (icons are coloured by the game through their material, so
        /// that is set aside too), and puts colours and materials back afterwards. The buttons keep their state (a
        /// pause icon stays a pause icon).
        /// </summary>
        private void SetControlsGreyed(bool grey)
        {
            Ungrey(greyed);
            if (!grey) return;
            SetPlayLocked(null); // the device change greys the play button too: from its real colours
            foreach (string name in GreyedControls)
                Grey(MusicPanelAccess.Get<Component>(panel, name), greyed);
        }

        /// <summary>Paints <paramref name="control"/> grey, noting its colours (and materials) in <paramref name="into"/>.</summary>
        private static void Grey(Component control, List<GreyedGraphic> into)
        {
            if (control == null) return;
            foreach (var graphic in control.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic.gameObject.name == "YT Device Lock") continue;
                bool ownMaterial = !(graphic is TMP_Text) && graphic.material != graphic.defaultMaterial;
                into.Add(new GreyedGraphic { Graphic = graphic, Color = graphic.color, Material = ownMaterial ? graphic.material : null });
                if (ownMaterial) graphic.material = null;
                graphic.color = new Color(DisabledGrey.r, DisabledGrey.g, DisabledGrey.b, graphic.color.a);
            }
        }

        /// <summary>Gives back the colours and materials noted in <paramref name="list"/>.</summary>
        private static void Ungrey(List<GreyedGraphic> list)
        {
            foreach (var g in list)
            {
                if (g.Graphic == null) continue;
                g.Graphic.color = g.Color;
                if (g.Material != null) g.Graphic.material = g.Material;
            }
            list.Clear();
        }

        /// <summary>
        /// Day / night changed while greyed: the game has just painted the controls in the new colour. Keep that
        /// colour to give back afterwards, and grey them again.
        /// </summary>
        private void RegreyAfterGameRecolor()
        {
            Regrey(greyed);
            Regrey(playGreyed);
        }

        private static void Regrey(List<GreyedGraphic> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var g = list[i];
                if (g.Graphic == null) continue;
                var now = g.Graphic.color;
                if (now.r == DisabledGrey.r && now.g == DisabledGrey.g && now.b == DisabledGrey.b) continue; // not repainted
                g.Color = now;
                list[i] = g;
                g.Graphic.color = new Color(DisabledGrey.r, DisabledGrey.g, DisabledGrey.b, now.a);
            }
        }

        private readonly List<GameObject> hiddenForSwitch = new List<GameObject>();
        private TextMeshProUGUI listMessage;
        private MusicPanel listMessageFor;

        /// <summary>
        /// If the song list is open: its categories and songs give way to "Switching audio device..." (the title and
        /// the close button stay). Everything comes back as it was afterwards.
        /// </summary>
        private void SetSongListReplaced(bool replaced)
        {
            var list = panel != null ? panel.songListPanel : null;
            if (list == null) return;
            if (replaced)
            {
                hiddenForSwitch.Clear();
                var exit = MusicPanelAccess.Get<Component>(panel, "exitButton");
                // Every category button and every song list (the game's and YouTube Music's).
                var parts = new List<Transform>();
                foreach (string name in LockedButtons)
                {
                    var button = MusicPanelAccess.Get<SelectedButtonController>(panel, name);
                    if (button != null) parts.Add(button.transform);
                }
                foreach (string name in LockedSections)
                {
                    var section = MusicPanelAccess.Get<GameObject>(panel, name);
                    if (section != null) parts.Add(section.transform);
                }
                if (ytButton != null) parts.Add(ytButton.transform);
                if (ytSection != null) parts.Add(ytSection.transform);
                foreach (var part in parts)
                {
                    var branch = BranchApartFrom(part, exit != null ? exit.transform : null, list.transform);
                    if (branch != null && branch.gameObject.activeSelf && !hiddenForSwitch.Contains(branch.gameObject))
                        hiddenForSwitch.Add(branch.gameObject);
                }
                foreach (var go in hiddenForSwitch) go.SetActive(false);
                Plugin.LogInfo("Device change: song list parts hidden: " + (hiddenForSwitch.Count == 0 ? "none"
                    : string.Join(", ", hiddenForSwitch.ConvertAll(g => g.name).ToArray())) + ".");
                if (listMessage == null || listMessageFor != panel) CreateListMessage(list.transform);
                listMessage.text = Text.SwitchingAudioDevice;
                listMessage.alpha = 1f;
                listMessage.gameObject.SetActive(true);
                listMessage.transform.SetAsLastSibling();
            }
            else
            {
                // Song lists are not simply put back: the category may have changed meanwhile (e.g. YT MUSIC picked
                // just as the device changed). Only the list of the category selected now comes back.
                bool listHidden = false;
                foreach (var go in hiddenForSwitch)
                {
                    if (go == null) continue;
                    if (IsSongListSection(go)) listHidden = true;
                    else go.SetActive(true);
                }
                if (listHidden)
                {
                    var current = CurrentSongListSection();
                    if (current != null) current.SetActive(true);
                }
                hiddenForSwitch.Clear();
                if (listMessage != null) listMessage.gameObject.SetActive(false);
            }
        }

        private bool IsSongListSection(GameObject go)
        {
            if (go == ytSection) return true;
            foreach (string name in LockedSections)
                if (ReferenceEquals(MusicPanelAccess.Get<GameObject>(panel, name), go)) return true;
            return false;
        }

        /// <summary>The song list of the category selected now: YouTube Music's, or the game's current category.</summary>
        private GameObject CurrentSongListSection()
        {
            if (ytMode) return ytSection;
            try
            {
                string category = MusicPanelAccess.Get<string>(panel, "currentMusicCategory");
                object value = MusicPanelAccess.Call(panel, "ConvertToMusicCategory", category);
                return MusicPanelAccess.Call(panel, "GetSectionForCategory", value) as GameObject;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not find the current song list: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// The ancestor of <paramref name="part"/> (inside <paramref name="root"/>) that does not also hold
        /// <paramref name="keep"/>: hiding it hides the part and nothing the close button needs.
        /// </summary>
        private static Transform BranchApartFrom(Transform part, Transform keep, Transform root)
        {
            if (part == null || !part.IsChildOf(root) || part == root) return null;
            var node = part;
            while (node.parent != null && node.parent != root && (keep == null || !keep.IsChildOf(node.parent))) node = node.parent;
            return keep != null && keep.IsChildOf(node) ? null : node;
        }

        private void CreateListMessage(Transform list)
        {
            var go = new GameObject("YT Device Message", typeof(RectTransform)) { layer = list.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(list, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(24f, 24f);
            rt.offsetMax = new Vector2(-24f, -24f);
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            listMessage = go.AddComponent<TextMeshProUGUI>();
            if (title != null)
            {
                listMessage.font = title.font;
                listMessage.fontSharedMaterial = title.fontSharedMaterial;
                listMessage.fontSize = title.fontSize;
                // The widget title is see-through while YouTube Music plays (its own two-line title shows instead).
                listMessage.color = new Color(title.color.r, title.color.g, title.color.b, 1f);
            }
            listMessage.alignment = TextAlignmentOptions.Center;
            listMessage.enableWordWrapping = true;
            listMessage.raycastTarget = false;
            listMessageFor = panel;
            go.SetActive(false);
        }

        /// <summary>
        /// With a game category the widget shows "Switching audio device..." instead of the song name, then the name
        /// again. (With YouTube Music the widget does it itself, see <see cref="SyncWidget"/>.)
        /// </summary>
        private void ShowDeviceMessageInGameTitle(bool show)
        {
            if (title == null || panel == null || TakingOver) return;
            if (show)
            {
                title.text = Text.SwitchingAudioDevice;
                restoreGameTitleAt = -1f;
            }
            else
            {
                restoreGameTitleAt = Time.unscaledTime; // puts the song name back (next frame)
            }
        }
    }
}
