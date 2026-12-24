using Enums;
using TMPro;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>The Playlist / album rows: the link, its check, and the name and author it found.</summary>
    internal sealed partial class OptionsTab
    {
        /// <summary>Badge (Valid / Not valid / Checking...) and the Info row for the link in the field.</summary>
        private void RefreshStatus()
        {
            var player = Plugin.Player;
            var pl = Playlist.Parse(linkInput.text);
            bool empty = linkInput.text.Trim().Length == 0;
            bool error = false;
            bool showsName = false;
            string badge;
            string info;

            if (!pl.IsValid)
            {
                badge = empty ? "" : Text.BadgeInvalid;
                info = pl.Error;
                error = !empty;
            }
            else
            {
                var probe = player.GetProbe(pl.Id, out string probedName);
                bool open = player.LoadedId == pl.Id && player.PlaylistName.Length > 0;
                if (probe == YtPlayer.ProbeResult.Ok || (open && probe != YtPlayer.ProbeResult.NotFound && probe != YtPlayer.ProbeResult.NoPlayable
                    && probe != YtPlayer.ProbeResult.Checking))
                {
                    badge = Text.BadgeValid;
                    info = open ? player.PlaylistName : probedName;
                    showsName = true;
                    if (!LinkChanged && !string.IsNullOrEmpty(info) && Plugin.PlaylistName.Value != info) Plugin.PlaylistName.Value = info;
                }
                else
                {
                    switch (probe)
                    {
                        case YtPlayer.ProbeResult.NotFound:
                            badge = Text.BadgeInvalid;
                            bool signedIn = player.LoggedIn ?? Plugin.SignedIn.Value == "yes";
                            info = signedIn ? Text.PlaylistNotFound : Text.PlaylistNotFoundSignIn;
                            error = true;
                            break;
                        case YtPlayer.ProbeResult.NoPlayable:
                            badge = Text.BadgeNoPlayable;
                            info = Text.NoPlayableSongs;
                            error = true;
                            break;
                        case YtPlayer.ProbeResult.Offline:
                            badge = Text.BadgeOffline;
                            info = Text.NoInternetCheck;
                            error = true;
                            break;
                        case YtPlayer.ProbeResult.Error:
                            badge = "";
                            info = Text.CheckFailed;
                            error = true;
                            break;
                        default:
                            if (probe != YtPlayer.ProbeResult.Checking && !LinkChanged && Plugin.PlaylistName.Value.Length > 0)
                            {
                                // Checked before: no need to start the player just to show it.
                                badge = Text.BadgeValid;
                                info = Plugin.PlaylistName.Value;
                                showsName = true;
                            }
                            else
                            {
                                badge = Text.BadgeChecking;
                                info = Text.NameUnknownYet;
                            }
                            break;
                    }
                }
            }

            if (player.SigningIn)
            {
                info = Text.SigningIn;
                showsName = false;
            }
            else if (transientStatus != null && Time.unscaledTime < transientUntil)
            {
                info = transientStatus;
                showsName = false;
            }

            // When Google last confirmed this very playlist: after "Valid", or after "No connection" (then the last
            // successful check).
            string confirmed = pl.IsValid ? PlaylistLastCheck(pl.Id) : null;
            // Known valid but no connection now: it cannot be confirmed; say so, with when it last was.
            if (badge == Text.BadgeValid && NoConnectionNow()) badge = Text.BadgeOffline;
            // On a second, smaller line: the state stays short and the date always fits (Spanish, German...).
            string shown = Colored(BadgeColor(badge), badge);
            if (confirmed != null && badge == Text.BadgeValid) shown += SecondLine(string.Format(Text.AccountLastChecked, confirmed));
            else if (confirmed != null && badge == Text.BadgeOffline) shown += SecondLine(string.Format(Text.LastSuccessfulCheck, confirmed));
            if (badgeText.text != shown) badgeText.text = shown;
            if (nameText.text != info) nameText.text = info;
            nameText.color = error ? ErrorColor : nameColor;
            RefreshInfoLayout(pl, showsName && !string.IsNullOrEmpty(info));
        }

        /// <summary>The badge's color: green when valid, red when not, orange when it cannot be used now.</summary>
        private static string BadgeColor(string badge) =>
            badge == Text.BadgeValid ? Good
            : badge == Text.BadgeInvalid ? Bad
            : badge == Text.BadgeNoPlayable || badge == Text.BadgeOffline ? Warning
            : null;

        /// <summary>
        /// Info row: "Name [name]   Artist|Author [who]" when it shows the playlist, or just a message from the row's
        /// start. Names stay on one line with "..."; messages may wrap.
        /// </summary>
        private void RefreshInfoLayout(PlaylistRef pl, bool showName)
        {
            SetShown(nameKeyLabel, showName);
            nameText.margin = new Vector4(showName ? 0f : 14f, 0f, 0f, 0f);
            nameText.enableWordWrapping = !showName;
            nameText.overflowMode = TextOverflowModes.Ellipsis;

            string owner = "";
            if (pl.IsValid && showName)
            {
                var player = Plugin.Player;
                owner = player.LoadedId == pl.Id && player.PlaylistOwner.Length > 0 ? player.PlaylistOwner : player.GetProbeOwner(pl.Id) ?? "";
                if (owner.Length == 0 && !LinkChanged) owner = Plugin.PlaylistOwner.Value;
                else if (owner.Length > 0 && !LinkChanged && Plugin.PlaylistOwner.Value != owner) Plugin.PlaylistOwner.Value = owner;
            }
            string label = owner.Length == 0 ? "" : pl.Kind == PlaylistKind.Album ? Text.ArtistLabel : Text.AuthorLabel;
            if (authorLabel.text != label) authorLabel.text = label;
            if (authorText.text != owner) authorText.text = owner;
            SetShown(authorLabel, showName && owner.Length > 0);
            SetShown(authorText, showName && owner.Length > 0);
        }

        /// <summary>Checks a newly typed link once the user stops typing.</summary>
        private void MaybeProbe()
        {
            var pl = Playlist.Parse(linkInput.text);
            if (!pl.IsValid || Time.unscaledTime - lastEdit < 1f) return;
            if (Plugin.Player.GetProbe(pl.Id, out _) != YtPlayer.ProbeResult.None) return;
            // With the mod on, the link must be checked this session before saving (see EnableAllowed).
            bool needed = LinkChanged || pendingEnabled || Plugin.PlaylistName.Value.Length == 0 || Plugin.PlaylistOwner.Value.Length == 0;
            if (needed && Plugin.Player.LoadedId != pl.Id) Plugin.Player.Probe(pl);
        }

        /// <summary>Refresh: checks the link again; for the playlist that is playing, also re-reads its songs.</summary>
        private void RefreshPlaylist()
        {
            PlaySound(Sounds.MainUIBaseButton);
            var pl = Playlist.Parse(linkInput.text);
            if (!pl.IsValid)
            {
                RefreshStatus();
                return;
            }
            if (Plugin.Player.GetProbe(pl.Id, out _) == YtPlayer.ProbeResult.Checking) return;
            refreshingId = pl.Id;
            transientStatus = null;
            Plugin.Player.Recheck(pl);
            Plugin.LogInfo("Refresh requested for " + pl.Id + ".");
            RefreshStatus();
        }

        /// <summary>Acts on the result of a Refresh once its check is done.</summary>
        private void FinishRefresh()
        {
            if (refreshingId == null) return;
            var player = Plugin.Player;
            var result = player.GetProbe(refreshingId, out string name);
            if (result == YtPlayer.ProbeResult.Checking || result == YtPlayer.ProbeResult.None) return;
            string id = refreshingId;
            refreshingId = null;
            bool playing = player.Ready && player.LoadedId == id;
            switch (result)
            {
                case YtPlayer.ProbeResult.Ok:
                    if (!string.IsNullOrEmpty(name) && !LinkChanged) Plugin.PlaylistName.Value = name;
                    if (playing)
                    {
                        player.RefreshCurrent();
                        ActivityLog.Write("playlist.refresh", new ActivityFields { PlaylistId = id });
                        Flash(Text.Refreshed);
                    }
                    else
                    {
                        Flash(Text.CheckedOk);
                    }
                    break;
                case YtPlayer.ProbeResult.Offline:
                    Flash(Text.NoInternetCheck);
                    break;
                case YtPlayer.ProbeResult.NoPlayable:
                    Flash(Text.NoPlayableSongs);
                    if (LinkChanged || !Plugin.Enabled.Value) break;
                    // The saved playlist has nothing playable now: same as finding out when opening it.
                    ActivityLog.Write("playlist.unplayable", new ActivityFields { PlaylistId = id });
                    Controller.Instance?.SetEnabled(false, Text.Reasons.NoPlayable);
                    pendingEnabled = false;
                    RefreshEnabled();
                    break;
                case YtPlayer.ProbeResult.NotFound:
                    if (LinkChanged || !Plugin.Enabled.Value) break;
                    // The saved playlist is gone: same as finding out when opening it.
                    ActivityLog.Write("playlist.unavailable", new ActivityFields { PlaylistId = id });
                    Controller.Instance?.SetEnabled(false, Text.Reasons.PlaylistUnavailable);
                    pendingEnabled = false;
                    RefreshEnabled();
                    break;
            }
        }

        /// <summary>When Google last confirmed this playlist (in the game's language), or null.</summary>
        private static string PlaylistLastCheck(string id)
        {
            string stored = Plugin.PlaylistCheckedAt.Value ?? "";
            int bar = stored.IndexOf('|');
            if (bar <= 0 || stored.Substring(0, bar) != id) return null;
            return System.DateTime.TryParse(stored.Substring(bar + 1), null, System.Globalization.DateTimeStyles.RoundtripKind, out var at)
                ? Text.DateTime(at.ToLocalTime()) : null;
        }
    }
}
