using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
internal sealed class OfficeButtonClickSound : MonoBehaviour, IPointerDownHandler, ISubmitHandler
{
    private Button button;

    private void Awake() => button = GetComponent<Button>();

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
