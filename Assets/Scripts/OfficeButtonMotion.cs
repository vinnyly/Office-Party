using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
internal sealed class OfficeButtonMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Button button;
    private Quaternion restRotation;
    private Vector3 restScale;
    private Color backgroundColor = Color.white;
    private bool hovered;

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
        if (!button.IsInteractable())
        {
            ResetPose();
            return;
        }

        float phase = SwayPhase(Time.unscaledTime);
        transform.localRotation = restRotation * SwayRotation(Time.unscaledTime);
        transform.localScale = restScale * (1f + 0.025f * Mathf.Sin(phase * 2f));
    }

    internal static Quaternion SwayRotation(float time) => Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(SwayPhase(time)));

    private static float SwayPhase(float time) => time * (2f * Mathf.PI / 3.2f);

    internal void SetBackground(Color color)
    {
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
        if (button == null || button.targetGraphic == null)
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
        ApplyBackground();
        ResetPose();
    }

    private void ResetPose()
    {
        transform.localRotation = restRotation;
        transform.localScale = restScale;
    }
}
