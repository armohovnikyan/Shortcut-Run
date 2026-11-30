using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One buff button of the in-run HUD: a small square with the icon and "xN" under it.
/// Off (faded, not pressable) while it can't be used: running, cooling down, none left, or after the finish.
/// The fade uses a CanvasGroup on the button (added by itself if missing) so the icon and text fade too.
/// Feedback (UiPressFeedback, optional): squeezes while pressed, bounces when the buff is used,
/// shakes when pressed while it can't be used.
/// </summary>
public class BuffUseButtonView : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
{
    [SerializeField] private Button button;
    [Tooltip("Gets the buff's icon. Always shown. Empty = keep the sprite set in the prefab.")]
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text countLabel;
    [Tooltip("Optional. A SEPARATE Image over the icon, Image Type = Filled (Radial 360); drains as the wait runs out. " +
             "Hidden while ready — so never the icon itself.")]
    [SerializeField] private Image cooldownFill;
    [Tooltip("Opacity of the whole button (icon and text included) while it can't be used.")]
    [SerializeField, Range(0f, 1f)] private float offAlpha = 0.45f;
    [Tooltip("Press / used / can't-use animation. Empty = the one on this object, if any.")]
    [SerializeField] private UiPressFeedback feedback;

    private CanvasGroup canvasGroup;
    private bool interactableOnPress;

    public void Bind(BuffViewModel viewModel)
    {
        if (!TryGetComponent(out canvasGroup)) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        if (feedback == null) TryGetComponent(out feedback);
        if (cooldownFill == icon) cooldownFill = null; // the fill hides itself when ready: it must not take the icon with it

        button.onClick.AddListener(() =>
        {
            bool used = viewModel.Use();
            if (feedback == null) return;
            if (used) feedback.Punch();
            else feedback.Shake();
        });
        if (icon != null)
        {
            if (viewModel.Icon != null) icon.sprite = viewModel.Icon;
            icon.enabled = true;
        }

        viewModel.Count.Bind(count => countLabel.text = $"x{count}");
        viewModel.CanUse.Bind(canUse =>
        {
            button.interactable = canUse;
            canvasGroup.alpha = canUse ? 1f : offAlpha;
        });
        viewModel.WaitLeft.Bind(waitLeft =>
        {
            if (cooldownFill == null) return;
            cooldownFill.fillAmount = waitLeft;
            cooldownFill.enabled = waitLeft > 0f;
        });
    }

    // Remembered on press: using the buff turns the button off before the click handlers below run.
    public void OnPointerDown(PointerEventData eventData) => interactableOnPress = button.interactable;

    // A press on a button that's off (cooling down, none left): Button ignores it, so the wiggle comes from here.
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!interactableOnPress && feedback != null) feedback.Shake();
    }
}
