using System;
using System.Collections;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// When Windows' output device changes (headphones turned on or off, unplugged, picked in Windows), the music
    /// pauses until the new device is ready and then comes back in softly: YouTube Music, the game's songs and its
    /// event music. Nothing is missed, and nothing plays on a device still connecting. Meanwhile the widget's controls
    /// are locked (see Controller.DeviceLock.cs).
    /// </summary>
    internal sealed partial class Controller
    {
        private const double GameSettleSeconds = 3.0;  // the device must stay the same 2 s, plus 1 s to wake up
        private const float MaxLockSeconds = 5f;       // controls unlock after this even if no device shows up
        private const float FadeInSeconds = 0.5f;

        private bool deviceSwitching;
        private float deviceSwitchStartedAt;

        /// <summary>True while the output device is changing, as far as the game's own sound is concerned.</summary>
        private static bool GameDeviceSettling =>
            DefaultAudioDevice.SecondsSinceChange < GameSettleSeconds || (DefaultAudioDevice.Known && DefaultAudioDevice.Id == null);

        /// <summary>Every frame (also outside the club and with a game category).</summary>
        private void FollowAudioDeviceChanges()
        {
            // pausedForDevice too: between the device being ready and the song being told to resume (later in the
            // same frame) the controls would otherwise unlock for one frame.
            bool switching = GameDeviceSettling || YtAudio.DeviceSettling || pausedForDevice || ResumingAfterDevice;
            if (switching && !deviceSwitching) deviceSwitchStartedAt = Time.unscaledTime;
            deviceSwitching = switching;
            SetControlsLocked(switching && Time.unscaledTime - deviceSwitchStartedAt < MaxLockSeconds);
            FollowForGameMusic();
            FollowForEventMusic();
        }

        // ---------- The game's songs ----------

        private bool pausedGameForDevice;
        private readonly Fade gameFade = new Fade();

        private void FollowForGameMusic()
        {
            var am = AudioManager.Instance;
            if (am == null || am.mainAudioSource == null) return;
            if (GameDeviceSettling)
            {
                // Only the game's own music, playing and not paused by the user (YouTube Music handles itself).
                if (pausedGameForDevice || TakingOver || !am.IsPlaying || am.IsPaused || !am.mainAudioSource.isPlaying) return;
                pausedGameForDevice = true;
                gameFade.Stop(this);
                am.PauseMusic(); // the game's own pause: its "song ended, play the next one" check stays quiet
                ActivityLog.Write("audioDevice.lost");
            }
            else if (pausedGameForDevice)
            {
                pausedGameForDevice = false;
                if (TakingOver || !am.IsPaused) return; // YouTube Music took over, or the user already resumed
                gameFade.Start(this, am.mainAudioSource, am.UnpauseMusic);
                ActivityLog.Write("audioDevice.change");
            }
        }

        // ---------- The game's event music (its own source, played instead of the songs during events) ----------

        private bool pausedEventForDevice;
        private readonly Fade eventFade = new Fade();

        private void FollowForEventMusic()
        {
            var source = AudioManager.Instance != null ? AudioManager.Instance.eventAudioSource : null;
            if (source == null) return;
            if (GameDeviceSettling)
            {
                if (pausedEventForDevice || !source.gameObject.activeInHierarchy || !source.isPlaying) return;
                pausedEventForDevice = true;
                eventFade.Stop(this);
                source.Pause();
            }
            else if (pausedEventForDevice)
            {
                pausedEventForDevice = false;
                if (source.gameObject.activeInHierarchy) eventFade.Start(this, source, source.UnPause);
            }
        }

        /// <summary>A fade-in of a game audio source; stopping it early puts the volume back.</summary>
        private sealed class Fade
        {
            private AudioSource source;
            private float volume;
            private Coroutine routine;

            public void Start(MonoBehaviour owner, AudioSource target, Action resume)
            {
                Stop(owner);
                source = target;
                volume = target.volume;
                target.volume = 0f;
                resume();
                routine = owner.StartCoroutine(Run());
            }

            public void Stop(MonoBehaviour owner)
            {
                if (routine == null) return;
                owner.StopCoroutine(routine);
                routine = null;
                if (source != null) source.volume = volume;
            }

            private IEnumerator Run()
            {
                for (float t = 0f; t < FadeInSeconds && source != null; t += Time.unscaledDeltaTime)
                {
                    source.volume = volume * (t / FadeInSeconds);
                    yield return null;
                }
                if (source != null) source.volume = volume;
                routine = null;
            }
        }

        // ---------- YouTube Music ----------

        /// <summary>The song was paused by the mod while the output device changes (see <see cref="YtAudio.DeviceSettling"/>).</summary>
        private bool pausedForDevice;
        private float deviceResumeUntil; // the resume after a device change is not the user's: not logged as track.resume
        private float resumingUntil;     // the song was told to resume and is not heard yet (at most until then)

        /// <summary>
        /// The new device is ready and the song was told to resume, but it is not heard yet (the page resumes, its
        /// sound comes back): the controls stay locked and the widget keeps showing it as playing until it is heard
        /// and the page reports it playing (5 s at most).
        /// </summary>
        private bool ResumingAfterDevice
        {
            get
            {
                if (resumingUntil <= 0f) return false;
                bool resumed = YtAudio.Sounding && Plugin.Player.Current.IsPlaying; // heard, and the page says so too
                if (resumed || Time.unscaledTime >= resumingUntil || !ytMode)
                {
                    resumingUntil = 0f;
                    YtAudio.Release(); // in case the sound never came back (no-op otherwise)
                }
                return resumingUntil > 0f;
            }
        }

        /// <summary>Pauses the song while YouTube Music's output moves to the new device, and resumes it once ready.</summary>
        private void FollowForYouTubeMusic(YtPlayer player)
        {
            if (YtAudio.DeviceSettling)
            {
                if (pausedForDevice || !player.Ready || !player.Current.IsPlaying) return; // already, or paused by the user
                pausedForDevice = true;
                YtAudio.Hold();
                player.Enqueue(CmdType.Pause);
                ActivityLog.Write("audioDevice.lost");
            }
            else if (pausedForDevice)
            {
                pausedForDevice = false;
                deviceResumeUntil = Time.unscaledTime + 3f;
                resumingUntil = Time.unscaledTime + 5f;
                YtAudio.ReleaseWhenSoundArrives();
                player.Enqueue(CmdType.Play);
                ActivityLog.Write("audioDevice.change");
            }
        }
    }
}
