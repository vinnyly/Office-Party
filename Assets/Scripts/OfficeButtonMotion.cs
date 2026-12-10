using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
internal sealed class OfficeButtonMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private const float PressDownSeconds = 0.035f;
    private const float PressUpSeconds = 0.09f;
    private Button button;
    private Quaternion restRotation;
    private Vector3 restScale;
    private Color backgroundColor = Color.white;
    private bool hovered;
    private bool styled;
    private float pressElapsed = float.PositiveInfinity;

    private void Awake()
    {
        button = GetComponent<Button>();
        restRotation = transform.localRotation;
        restScale = transform.localScale;
        ApplyBackground();
    }

    private void LateUpdate()
    {
        ApplyBackground();
        if (!styled && float.IsPositiveInfinity(pressElapsed)) return;
        float time = Time.unscaledTime;
        bool sway = styled && button.IsInteractable();
        if (styled) transform.localRotation = sway ? restRotation * SwayRotation(time) : restRotation;
        float idleScale = sway ? 1f + 0.025f * Mathf.Sin(SwayPhase(time) * 2f) : 1f;
        float press = pressElapsed < PressDownSeconds
            ? Mathf.SmoothStep(0f, 1f, pressElapsed / PressDownSeconds)
            : 1f - Mathf.SmoothStep(0f, 1f, (pressElapsed - PressDownSeconds) / PressUpSeconds);
        transform.localScale = restScale * (idleScale * (1f - 0.10f * press));
        pressElapsed = pressElapsed >= PressDownSeconds + PressUpSeconds
            ? float.PositiveInfinity
            : pressElapsed + Mathf.Min(Time.unscaledDeltaTime, PressDownSeconds);
    }

    internal void PlayPress()
    {
        if (!styled && float.IsPositiveInfinity(pressElapsed)) restScale = transform.localScale;
        pressElapsed = 0f;
    }

    internal static Quaternion SwayRotation(float time) => Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(SwayPhase(time)));

    private static float SwayPhase(float time) => time * (2f * Mathf.PI / 3.2f);

    internal void SetBackground(Color color)
    {
        styled = true;
        backgroundColor = color;
        ApplyBackground();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        ApplyBackground();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        ApplyBackground();
    }

    private void ApplyBackground()
    {
        if (!styled || button == null || button.targetGraphic == null)
            return;

        Color color = backgroundColor;
        if (hovered && button.IsInteractable())
            color = Color.Lerp(color, Color.black, 0.08f);
        if (button.targetGraphic.color != color)
            button.targetGraphic.color = color;
    }

    private void OnDisable()
    {
        hovered = false;
        bool restoreScale = styled || !float.IsPositiveInfinity(pressElapsed);
        pressElapsed = float.PositiveInfinity;
        ApplyBackground();
        if (styled) transform.localRotation = restRotation;
        if (restoreScale) transform.localScale = restScale;
    }
}
