using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class MasterVolumeBar : Selectable, IDragHandler, IInitializePotentialDragHandler, IScrollHandler
{
    private const string PreferenceKey = "MasterVolume";
    private const float Step = 0.05f;
    private MasterVolumeTrack track;
    private RectTransform divider;
    private TMP_Text percent;
    private float dragOffset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RestoreVolume() => AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(PreferenceKey, 1f));

    internal void Bind(MasterVolumeTrack volumeTrack, RectTransform handle, TMP_Text value)
    {
        track = volumeTrack;
        divider = handle;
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

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        percent.color = OfficeUITheme.Amber;
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        base.OnDeselect(eventData);
        percent.color = OfficeUITheme.Ink;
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
        if (!TryGetPointerX(eventData, out float x)) return;
        dragOffset = RectTransformUtility.RectangleContainsScreenPoint(divider, eventData.position, eventData.pressEventCamera)
            ? x - divider.anchoredPosition.x : 0f;
        SetVolumeAt(x - dragOffset);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
        if (TryGetPointerX(eventData, out float x)) SetVolumeAt(x - dragOffset);
    }

    private bool TryGetPointerX(PointerEventData eventData, out float x)
    {
        bool found = RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
            eventData.position, eventData.pressEventCamera, out Vector2 point);
        x = point.x;
        return found;
    }

    private void SetVolumeAt(float x) => SetVolume(track.VolumeAt(x));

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
        if (track == null) return;
        float volume = AudioListener.volume;
        track.SetVolume(volume);
        divider.anchoredPosition = track.DividerPosition(volume);
        percent.SetText("{0}%", Mathf.RoundToInt(volume * 100f));
    }
}

[RequireComponent(typeof(CanvasRenderer))]
internal sealed class MasterVolumeTrack : MaskableGraphic
{
    private const float Border = 2f;
    private static readonly Color32 Yellow = new Color32(255, 196, 15, 255);
    private float volume;

    internal void SetVolume(float value)
    {
        volume = value;
        SetVerticesDirty();
    }

    internal float VolumeAt(float x) => Mathf.InverseLerp(rectTransform.rect.xMin + Border,
        rectTransform.rect.xMax - Border, x);

    private float Bottom(float value) => Mathf.Lerp(-0.38f, -0.26f, value) * rectTransform.rect.height;
    private float Top(float value) => Mathf.Lerp(0.13f, 0.44f, value) * rectTransform.rect.height;

    internal Vector2 DividerPosition(float value)
    {
        Rect rect = rectTransform.rect;
        return new Vector2(Mathf.Lerp(rect.xMin + Border, rect.xMax - Border, value), (Bottom(value) + Top(value)) * 0.5f);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        AddSection(mesh, rect.xMin, rect.xMax, 0f, 1f, 0f, Color.black);
        if (volume > 0f)
            AddSection(mesh, rect.xMin + Border, DividerPosition(volume).x, 0f, volume, Border, Yellow);
    }

    private void AddSection(VertexHelper mesh, float left, float right, float start, float end, float inset, Color32 color)
    {
        int index = mesh.currentVertCount;
        mesh.AddVert(new Vector2(left, Bottom(start) + inset), color, Vector2.zero);
        mesh.AddVert(new Vector2(left, Top(start) - inset), color, Vector2.zero);
        mesh.AddVert(new Vector2(right, Top(end) - inset), color, Vector2.zero);
        mesh.AddVert(new Vector2(right, Bottom(end) + inset), color, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}

[RequireComponent(typeof(CanvasRenderer))]
internal sealed class MasterVolumeDivider : Image, IPointerEnterHandler, IPointerExitHandler
{
    public void OnPointerEnter(PointerEventData eventData) => color = new Color32(224, 224, 224, 255);
    public void OnPointerExit(PointerEventData eventData) => color = Color.white;

    protected override void OnDisable()
    {
        color = Color.white;
        base.OnDisable();
    }
}
