using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class MasterVolumeDial : Selectable, IDragHandler, IInitializePotentialDragHandler, IScrollHandler
{
    internal const float Sweep = 270f;
    private const string PreferenceKey = "MasterVolume";
    private const float Step = 0.05f;
    private Image fill;
    private RectTransform pointer;
    private TMP_Text percent;
    private float lastAngle;
    private float dragVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RestoreVolume() => AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(PreferenceKey, 1f));

    internal void Bind(Image arc, RectTransform needle, TMP_Text value)
    {
        fill = arc;
        pointer = needle;
        percent = value;
        Refresh();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Refresh();
    }

    internal void SetReturnTarget(Selectable target)
    {
        navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = target, selectOnDown = target };
    }

    public override void OnMove(AxisEventData eventData)
    {
        if (IsInteractable() && (eventData.moveDir is MoveDirection.Left or MoveDirection.Right))
        {
            SetVolume(AudioListener.volume + (eventData.moveDir == MoveDirection.Left ? -Step : Step));
            eventData.Use();
        }
        else base.OnMove(eventData);
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (IsInteractable() && eventData.scrollDelta.y != 0f)
            SetVolume(AudioListener.volume + Mathf.Sign(eventData.scrollDelta.y) * Step);
    }

    public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

    public override void OnPointerDown(PointerEventData eventData)
    {
        base.OnPointerDown(eventData);
        if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
        lastAngle = PointerAngle(eventData);
        dragVolume = Mathf.Clamp01(0.5f + lastAngle / Sweep);
        SetVolume(dragVolume);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
        float angle = PointerAngle(eventData);
        dragVolume = Mathf.Clamp01(dragVolume + Mathf.DeltaAngle(lastAngle, angle) / Sweep);
        lastAngle = angle;
        SetVolume(dragVolume);
    }

    private float PointerAngle(PointerEventData eventData)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, eventData.position,
            eventData.pressEventCamera, out Vector2 point);
        return Mathf.Atan2(point.x, point.y) * Mathf.Rad2Deg;
    }

    private void SetVolume(float value)
    {
        value = Mathf.Round(Mathf.Clamp01(value) * 100f) / 100f;
        if (AudioListener.volume == value) return;
        AudioListener.volume = value;
        PlayerPrefs.SetFloat(PreferenceKey, value);
        Refresh();
    }

    private void Refresh()
    {
        if (fill == null) return;
        float volume = AudioListener.volume;
        fill.fillAmount = volume * Sweep / 360f;
        pointer.localRotation = Quaternion.Euler(0f, 0f, (0.5f - volume) * Sweep);
        percent.SetText("{0}%", Mathf.RoundToInt(volume * 100f));
    }
}
