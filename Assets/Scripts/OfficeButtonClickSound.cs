using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button), typeof(OfficeButtonMotion))]
internal sealed class OfficeButtonClickSound : MonoBehaviour, IPointerDownHandler, ISubmitHandler
{
    private Button button;
    private OfficeButtonMotion motion;

    private void Awake()
    {
        button = GetComponent<Button>();
        motion = GetComponent<OfficeButtonMotion>();
        button.onClick.AddListener(motion.PlayPress);
    }

    private void OnDestroy()
    {
        if (button != null && motion != null) button.onClick.RemoveListener(motion.PlayPress);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            PlayIfInteractable();
    }

    public void OnSubmit(BaseEventData eventData) => PlayIfInteractable();

    private void PlayIfInteractable()
    {
        if (button.enabled && button.IsInteractable())
            OfficeSounds.PlayMouseClick();
    }
}
