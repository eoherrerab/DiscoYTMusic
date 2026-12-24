using System;
using System.Collections.Generic;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>Checking that a playlist/album exists (Options link field, Refresh, game start), in its own tab.</summary>
    internal sealed partial class YtPlayer
    {
        public enum ProbeResult
        {
            None,
            Checking,
            Ok,
            /// <summary>YouTube Music said the playlist does not exist or is private.</summary>
            NotFound,
            /// <summary>Could not check (timeout, player problem...).</summary>
            Error,
            /// <summary>Could not check: no internet connection.</summary>
            Offline,
            /// <summary>The playlist exists, but none of its songs can be played (all greyed out).</summary>
            NoPlayable,
        }

        private readonly object probeLock = new object();
        private readonly Dictionary<string, ProbeResult> probeResults = new Dictionary<string, ProbeResult>();
        private readonly Dictionary<string, string> probeNames = new Dictionary<string, string>();
        private readonly Dictionary<string, string> probeOwners = new Dictionary<string, string>();

        /// <summary>Result of the last check of <paramref name="id"/>, and the playlist's name if it was found.</summary>
        public ProbeResult GetProbe(string id, out string name)
        {
            lock (probeLock)
            {
                probeNames.TryGetValue(id, out name);
                return probeResults.TryGetValue(id, out var result) ? result : ProbeResult.None;
            }
        }

        public string GetProbeOwner(string id)
        {
            lock (probeLock) return probeOwners.TryGetValue(id, out var owner) ? owner : null;
        }

        /// <summary>Checks a playlist unless it was already checked (failed checks are retried).</summary>
        public void Probe(PlaylistRef pl)
        {
            lock (probeLock)
            {
                if (probeResults.TryGetValue(pl.Id, out var previous) && previous != ProbeResult.Error && previous != ProbeResult.Offline)
                    return;
                probeResults[pl.Id] = ProbeResult.Checking;
            }
            Start();
            Post(new Cmd { Type = CmdType.Probe, Playlist = pl });
        }

        /// <summary>Forgets the cached check for this playlist and checks it again.</summary>
        public void Recheck(PlaylistRef pl)
        {
            lock (probeLock) probeResults.Remove(pl.Id);
            Probe(pl);
        }

        private void ClearProbes()
        {
            lock (probeLock) probeResults.Clear();
        }

        private void SetProbe(string id, ProbeResult result, string name)
        {
            lock (probeLock)
            {
                probeResults[id] = result;
                if (name != null) probeNames[id] = name;
            }
        }

        private const int MaxProbePages = 10; // about 1000 songs

        /// <summary>
        /// True only if the song list was read to its end and none of its songs can be played. Stops at the first
        /// playable song (almost always in the first batch, already on the page); reads at most
        /// <see cref="MaxProbePages"/> batches; anything unexpected counts as "has one" (never blocks a good playlist).
        /// </summary>
        private bool HasNoPlayableSong(IPage tab, string id)
        {
            try
            {
                object page = Json.Parse(tab.Evaluate(PlayerScripts.FirstPageJs, awaitPromise: true, timeoutMs: 30000));
                for (int pages = 1; ; pages++)
                {
                    if (Json.Str(page, "error") != null) return false;
                    foreach (var item in Json.Arr(Json.Get(page, "items")) ?? new List<object>())
                        if (Json.Bool(item, "playable", def: true)) return false;
                    string token = Json.Str(page, "token");
                    if (string.IsNullOrEmpty(token))
                    {
                        log("Playlist check " + id + ": none of its songs can be played.");
                        return true;
                    }
                    if (pages >= MaxProbePages)
                    {
                        logWarn("Playlist check " + id + ": no playable song in its first " + pages + " batches; accepted without reading further.");
                        return false;
                    }
                    page = Json.Parse(tab.Evaluate(PlayerScripts.MorePageJs.Replace("__TOKEN__", Json.Quote(token)), awaitPromise: true, timeoutMs: 30000));
                }
            }
            catch (Exception e)
            {
                logWarn("Playlist check " + id + ": could not look for a playable song (" + e.Message + ").");
                return false;
            }
        }

        private void RunProbe(PlaylistRef pl)
        {
            new Thread(() =>
            {
                string tab = "probe-" + pl.Id;
                bool opened = false;
                try
                {
                    // No connection: say so at once instead of waiting for the page to time out.
                    if (Offline || !IsOnline())
                    {
                        SetProbe(pl.Id, ProbeResult.Offline, null);
                        log("Playlist check " + pl.Id + ": not possible (no connection).");
                        return;
                    }
                    IPage probeTab = host.OpenTab(tab, pl.PageUrl);
                    opened = true;
                    WaitForApp(probeTab);
                    object answer = Json.Parse(probeTab.Evaluate(PlayerScripts.ProbeJs, awaitPromise: true, timeoutMs: 20000));
                    bool ok = Json.Bool(answer, "ok");
                    if (Json.Get(answer, "loggedIn") is bool signedIn)
                    {
                        loggedIn = signedIn ? 1 : 0;
                        AccountConfirmed(); // a page just loaded for the check
                    }
                    if (ok) lock (probeLock) probeOwners[pl.Id] = Json.Str(answer, "owner") ?? "";

                    // Only an explicit answer from YouTube Music means "not available"; a timeout is "could not check".
                    var result = ok ? ProbeResult.Ok : Json.Str(answer, "error") == "timeout" ? ProbeResult.Error : ProbeResult.NotFound;
                    if (ok && HasNoPlayableSong(probeTab, pl.Id)) result = ProbeResult.NoPlayable;
                    if (result == ProbeResult.Error && !IsOnline()) result = ProbeResult.Offline;
                    if (result != ProbeResult.Offline && result != ProbeResult.Error) Offline = false;
                    if (result == ProbeResult.Ok) PlaylistConfirmed(pl.Id);
                    SetProbe(pl.Id, result, Json.Str(answer, "name"));
                    log("Playlist check " + pl.Id + ": " + (result == ProbeResult.NoPlayable ? "no playable song"
                        : ok ? "OK \"" + Json.Str(answer, "name") + "\""
                        : "not available (" + Json.Str(answer, "error") + ")"));
                }
                catch (Exception e)
                {
                    SetProbe(pl.Id, IsOnline() ? ProbeResult.Error : ProbeResult.Offline, null);
                    logWarn("Playlist check failed: " + e.Message + (Offline ? " (no connection)" : ""));
                }
                finally
                {
                    if (opened) host.CloseTab(tab);
                }
            }) { IsBackground = true, Name = "DiscoYTMusic-probe" }.Start();
        }
    }
}
