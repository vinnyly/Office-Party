using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class OfficeSounds : ScriptableObject
{
    [SerializeField] private AudioClip wallBump;
    [SerializeField] private AudioClip obstacleBump;
    [SerializeField] private AudioClip capture;
    [SerializeField] private AudioClip mouseClick;
    [SerializeField] private AudioClip gameEnd;
    [SerializeField] private AudioClip keyHit;
    [SerializeField] private AudioClip speedUpWarning;
    [SerializeField] private AudioClip stunned;
    [SerializeField] private AudioClip saved;
    [SerializeField] private AudioClip bossNotice1;
    [SerializeField] private AudioClip bossNotice2;
    [SerializeField] private AudioClip paperTossNotice1;
    [SerializeField] private AudioClip paperTossNotice2;

    private static OfficeSounds library;
    private static AudioSource source;

    private static OfficeSounds Library =>
        library != null ? library : library = Resources.Load<OfficeSounds>("Office Sounds");

    internal static void PlayWallBump() => Play(Library?.wallBump, 1f);
    internal static void PlayObstacleBump(AudioSource output = null) => Play(Library?.obstacleBump, 1f, output);
    internal static void PlayCapture() => Play(Library?.capture, 0.7f);
    internal static void PlayGameEnd() => Play(Library?.gameEnd, 1.65f);
    internal static AudioClip KeyHit => Library?.keyHit;

    internal static void PlaySpeedUpWarning(AudioSource warningSource)
    {
        AudioClip clip = Library?.speedUpWarning;
        if (clip == null)
            return;

        warningSource.clip = clip;
        warningSource.volume = 0.5f;
        warningSource.Play();
        warningSource.SetScheduledEndTime(AudioSettings.dspTime + 4.0);
    }

    internal static void PlayRescue()
    {
        Play(Library?.stunned, 1f);
        Play(Library?.saved, 0.5f);
    }

    internal static void PlayBossNotice(bool useSecondClip) =>
        Play(useSecondClip ? Library?.bossNotice2 : Library?.bossNotice1, 0.5f);

    internal static void PlayPaperTossNotice(AudioSource effectsAudio)
    {
        Play(Library?.paperTossNotice1, 0.5f, effectsAudio);
        Play(Library?.paperTossNotice2, 0.5f, effectsAudio);
    }

    internal static void AddButtonClick(Button button)
    {
        if (!button.TryGetComponent<OfficeButtonClickSound>(out _))
            button.gameObject.AddComponent<OfficeButtonClickSound>();
        if (button.targetGraphic is TMP_Text label) label.fontStyle |= FontStyles.UpperCase;

        AudioClip click = Library?.mouseClick;
        if (click != null && click.loadState == AudioDataLoadState.Unloaded)
            click.LoadAudioData();
        if (click != null) EnsureSource();
    }

    internal static void PlayMouseClick() => Play(Library?.mouseClick, 0.65f);

    private static void Play(AudioClip clip, float volume, AudioSource output = null)
    {
        if (clip == null)
            return;

        (output != null ? output : EnsureSource()).PlayOneShot(clip, volume);
    }

    private static AudioSource EnsureSource()
    {
        if (source == null)
        {
            var host = new GameObject("Office Sound Effects");
            DontDestroyOnLoad(host);
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
        }

        return source;
    }
}
