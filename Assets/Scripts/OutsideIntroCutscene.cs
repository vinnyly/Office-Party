using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class OutsideIntroCutscene : MonoBehaviour
{
    [Header("Camera cuts, in playback order")]
    [SerializeField] private Camera[] shots;
    [SerializeField] private Camera menuCamera;

    [Header("Cast")]
    [SerializeField] private Animator boss;
    [SerializeField] private AnimationClip naggingGesture;
    [SerializeField] private Animator worker;

    [Header("Soundtrack")]
    [SerializeField] private AudioClip birdsChirping;
    [SerializeField] private AudioClip nagging;
    [SerializeField] private AudioClip angry;
    [SerializeField] private AudioClip menuTheme;

    [Header("Screen overlays")]
    [SerializeField] private GameObject mainMenu;
    [SerializeField] private Button startButton;
    [SerializeField] private string gameplayScene;

    private Camera activeCamera;
    private AudioSource soundtrack;
    private AudioSource reaction;
    private PlayableGraph bossAnimation;
    private Transform head;
    private Quaternion restingHeadRotation;
    private double startedAt;
    private double shakeStartedAt;
    private bool shaking;

    private IEnumerator Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;
        foreach (Camera shot in shots)
            shot.gameObject.SetActive(shot == shots[0]);
        activeCamera = shots[0];
        menuCamera.gameObject.SetActive(false);
        mainMenu.SetActive(false);
        startButton.onClick.AddListener(StartGame);

        soundtrack = CreateLoopingSource(birdsChirping, 0.68f);
        reaction = CreateLoopingSource(angry, 0.85f);
        nagging.LoadAudioData();
        menuTheme.LoadAudioData();
        head = worker.GetBoneTransform(HumanBodyBones.Head);
        soundtrack.Play();

        // Give the establishing shot a frame to render before starting its clock.
        yield return null;
        startedAt = Time.timeAsDouble;

        yield return CutAt(3);
        CutTo(shots[1]);
        soundtrack.Stop();
        soundtrack.clip = nagging;
        soundtrack.Play();

        yield return CutAt(6.5);
        CutTo(shots[2]);
        boss.applyRootMotion = false;
        AnimationPlayableUtilities.PlayClip(boss, naggingGesture, out bossAnimation);

        yield return CutAt(10);
        CutTo(shots[3]);
        restingHeadRotation = head.localRotation;
        shakeStartedAt = Time.timeAsDouble;
        shaking = true;
        reaction.Play();

        yield return CutAt(12.5);
        CutTo(shots[4]);

        yield return CutAt(14.5);
        activeCamera.cullingMask = 0;
        activeCamera.clearFlags = CameraClearFlags.SolidColor;
        activeCamera.backgroundColor = Color.black;
        soundtrack.Stop();
        reaction.Stop();
        shaking = false;
        head.localRotation = restingHeadRotation;
        bossAnimation.Destroy();

        yield return CutAt(17.5);
        CutTo(menuCamera);
        mainMenu.SetActive(true);
        Cursor.visible = true;
        startButton.Select();
        soundtrack.clip = menuTheme;
        soundtrack.Play();
    }

    private WaitUntil CutAt(double seconds) =>
        new WaitUntil(() => Time.timeAsDouble >= startedAt + seconds);

    private void CutTo(Camera next)
    {
        // Each shot carries its own listener as well as its authored lens and framing.
        activeCamera.gameObject.SetActive(false);
        next.gameObject.SetActive(true);
        activeCamera = next;
    }

    private AudioSource CreateLoopingSource(AudioClip clip, float volume)
    {
        clip.LoadAudioData();
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.clip = clip;
        source.volume = volume;
        return source;
    }

    private void LateUpdate()
    {
        if (!shaking) return;

        float seconds = (float)(Time.timeAsDouble - shakeStartedAt);
        float yaw = 2f * Mathf.Sin(seconds * 11f * 2f * Mathf.PI);
        Vector3 vertical = head.parent.InverseTransformDirection(Vector3.up);
        head.localRotation = Quaternion.AngleAxis(yaw, vertical) * restingHeadRotation;
    }

    private void StartGame()
    {
        if (!startButton.interactable) return;
        startButton.interactable = false;
        soundtrack.Stop();
        SceneManager.LoadSceneAsync(gameplayScene);
    }

    private void OnDestroy()
    {
        if (bossAnimation.IsValid())
            bossAnimation.Destroy();
    }
}
