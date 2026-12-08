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

    private static OfficeSounds library;
    private static AudioSource source;

    private static OfficeSounds Library =>
        library != null ? library : library = Resources.Load<OfficeSounds>("Office Sounds");

    internal static void PlayWallBump() => Play(Library?.wallBump, 1f);
    internal static void PlayObstacleBump() => Play(Library?.obstacleBump, 1f);
    internal static void PlayCapture() => Play(Library?.capture, 0.7f);
    internal static void PlayGameEnd() => Play(Library?.gameEnd, 1.65f);
    internal static AudioClip KeyHit => Library?.keyHit;

    internal static void AddButtonClick(Button button)
    {
        if (!button.TryGetComponent<OfficeButtonClickSound>(out _))
            button.gameObject.AddComponent<OfficeButtonClickSound>();

        AudioClip click = Library?.mouseClick;
        if (click != null && click.loadState == AudioDataLoadState.Unloaded)
            click.LoadAudioData();
    }

    internal static void PlayMouseClick() => Play(Library?.mouseClick, 0.65f);

    private static void Play(AudioClip clip, float volume)
    {
        if (clip == null)
            return;

        if (source == null)
        {
            var host = new GameObject("Office Sound Effects");
            DontDestroyOnLoad(host);
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
        }

        source.PlayOneShot(clip, volume);
    }
}
