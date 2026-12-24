using System;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>The YouTube Music account: signing in and out, and checking with Google that the session is still valid.</summary>
    internal sealed partial class YtPlayer
    {
        private volatile int loggedIn = -1; // -1 unknown, 0 no, 1 yes

        public bool? LoggedIn => loggedIn >= 0 ? loggedIn == 1 : (bool?)null;

        /// <summary>
        /// When Google last confirmed the sign-in state (UTC ticks; 0: not yet): a page freshly loaded, a playlist
        /// check, or the account check at the start of a song. A page kept open only repeats what it was told then.
        /// </summary>
        public long AccountConfirmedTicks => Interlocked.Read(ref accountConfirmedTicks);
        private long accountConfirmedTicks;
        private bool freshPage;                  // the next sign-in reading comes from a page just loaded
        private string accountCheckedFor;        // the song the account was last checked at
        private DateTime nextAccountCheck = DateTime.MinValue;
        private bool accountCheckOff;            // its answers proved unreliable: not asked any more this session
        private string lastAccountCheckError;
        private const double AccountCheckMinSeconds = 60; // quick skipping does not turn into many requests

        private DateTime accountCheckUntil = DateTime.MinValue;
        private bool freshAfterAccountReload;    // reopened because the session was no longer valid
        private bool accountCheckWorked;         // its first answer is logged once

        private void AccountConfirmed() => Interlocked.Exchange(ref accountConfirmedTicks, DateTime.UtcNow.Ticks);

        // ---------- Commands (game thread) ----------

        public void CheckAccount()
        {
            CheckingAccount = true;
            loggedIn = -1;
            Start();
            Post(new Cmd { Type = CmdType.CheckAccount });
        }

        public void SignIn(bool switchAccount = false)
        {
            if (SigningIn) return;
            SigningIn = true;
            loggedIn = -1;
            ClearProbes();
            Status = Text.SigningIn;
            Start();
            Post(new Cmd { Type = CmdType.SignIn, Value = switchAccount ? 1 : 0 });
        }

        public void SignOut()
        {
            Start();
            Post(new Cmd { Type = CmdType.SignOut });
        }

        // ---------- Worker ----------

        private void FinishSignIn(string why)
        {
            SigningIn = false;
            Status = "";
            log("Sign-in finished (" + why + ").");
            if (why == "signed in") ActivityLog.Write("account.signIn", new ActivityFields { SignedIn = true });
            host.Window("park");
            Win32.FocusGame();
            ClearProbes();
            if (wanted != null) LoadPlaylist(wanted);
            else Navigate(page, "about:blank");
        }

        /// <summary>
        /// At the start of each song (at most once a minute), while the page says "signed in": asks Google whether the
        /// session is still valid (signed out elsewhere, password changed, account removed). If not, the playlist is
        /// reopened at that song, just started: the page then knows, and whether the playlist can still be played
        /// shows at once.
        /// </summary>
        private void CheckAccountAtSongStart(PlayerSnapshot snap)
        {
            if (accountCheckOff || !Ready || Offline || SigningIn || loggedIn != 1 || wanted == null) return;
            if (snap.State != 1 || snap.Ad || string.IsNullOrEmpty(snap.VideoId) || snap.VideoId == accountCheckedFor) return;
            if (DateTime.UtcNow < nextAccountCheck) return;
            accountCheckedFor = snap.VideoId;
            nextAccountCheck = DateTime.UtcNow.AddSeconds(AccountCheckMinSeconds);
            object answer;
            try { answer = Json.Parse(page.Evaluate(PlayerScripts.AccountCheckJs, awaitPromise: true, timeoutMs: 10000)); }
            catch (Exception e) { answer = null; NoteAccountCheckError(e.Message); return; }
            if (Json.Get(answer, "signedIn") is bool signedIn)
            {
                AccountConfirmed();
                if (signedIn)
                {
                    freshAfterAccountReload = false;
                    if (!accountCheckWorked) log("Account check: session confirmed by Google (checked again at each new song, at most once a minute).");
                    accountCheckWorked = true;
                    return;
                }
                if (freshAfterAccountReload)
                {
                    // Just reopened for this very reason and the page says "signed in" again: the answer is not to be
                    // trusted (YouTube Music changed it). No more checks, rather than reopening at every song.
                    accountCheckOff = true;
                    logWarn("Account check: its answer disagrees with the page; not checked again this session.");
                    return;
                }
                loggedIn = 0;
                freshAfterAccountReload = true;
                log("YouTube Music account: the session is no longer valid (signed out elsewhere?); reopening the playlist at the current song.");
                LoadPlaylist(wanted, snap.VideoId);
                return;
            }
            NoteAccountCheckError(Json.Str(answer, "error") ?? "no answer");
        }

        private void NoteAccountCheckError(string error)
        {
            if (error == lastAccountCheckError) return;
            lastAccountCheckError = error;
            log("Account check: could not tell (" + error + ").");
        }
    }
}
