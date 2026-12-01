using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Flat page-turn between two spellbook layers: the one underneath and an overlay book that sits on top.
/// A blank leaf folds into the spine and unfolds on the other side, while the overlay is clipped to the
/// right half so each side shows the correct page. Assumes the spine is at the horizontal centre.
/// </summary>
public class BookPageTurn
{
    private const float PageWidth = 480f;
    private const float PageHeight = 600f;

    private readonly RectMask2D _mask;
    private readonly Image _backdrop;
    private readonly RectTransform _leaf;
    private readonly Image _shade;
    private readonly GameObject _blocker;

    public bool IsTurning { get; private set; }

    /// <param name="parent">Stretched container the overlay lives in; the leaf is drawn above it.</param>
    /// <param name="overlay">Root of the book drawn on top (stretched to the parent).</param>
    public BookPageTurn(RectTransform parent, GameObject overlay)
    {
        _mask = overlay.GetComponent<RectMask2D>();
        if (_mask == null) _mask = overlay.AddComponent<RectMask2D>();
        _mask.enabled = false;
        // RectMask2D doesn't clip a graphic on its own object, so this is switched off while turning.
        _backdrop = overlay.GetComponent<Image>();

        // Swallows clicks while a page is in the air.
        var blocker = NewImage("TurnBlocker", parent, Color.clear);
        blocker.raycastTarget = true;
        Stretch(blocker.rectTransform, 0f);
        _blocker = blocker.gameObject;

        var border = NewImage("TurningPage", parent, new Color32(0x6b, 0x4a, 0x2b, 0xff));
        _leaf = border.rectTransform;
        _leaf.anchorMin = _leaf.anchorMax = new Vector2(0.5f, 0.5f);
        _leaf.sizeDelta = new Vector2(PageWidth, PageHeight);

        Stretch(NewImage("Paper", _leaf, new Color32(0xf1, 0xe3, 0xbf, 0xff)).rectTransform, 5f);
        Stretch(NewImage("InnerLine", _leaf, new Color32(0xbf, 0xa8, 0x82, 0xff)).rectTransform, 16f);
        Stretch(NewImage("InnerPaper", _leaf, new Color32(0xf1, 0xe3, 0xbf, 0xff)).rectTransform, 18f);
        _shade = NewImage("Shade", _leaf, Color.clear);
        Stretch(_shade.rectTransform, 0f);

        Hide();
    }

    /// <summary>
    /// forward: right page turns to the left, revealing the overlay. Otherwise the overlay is turned away.
    /// </summary>
    public IEnumerator Turn(bool forward, float duration, Action onDone)
    {
        IsTurning = true;
        _blocker.SetActive(true);
        _blocker.transform.SetAsLastSibling();
        _leaf.gameObject.SetActive(true);
        _leaf.SetAsLastSibling();

        // While turning, the overlay only shows its right-hand page.
        _mask.enabled = true;
        if (_backdrop != null) _backdrop.enabled = false;
        var parent = (RectTransform)_mask.transform;
        _mask.padding = new Vector4(parent.rect.width * 0.5f, 0f, 0f, 0f);

        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            Pose(elapsed / duration, forward);
            yield return null;
        }

        Hide();
        onDone?.Invoke();
    }

    /// <summary>Puts everything back to rest (also used if the menu is torn down mid-turn).</summary>
    public void Hide()
    {
        IsTurning = false;
        if (_mask != null)
        {
            _mask.padding = Vector4.zero;
            _mask.enabled = false;
        }
        if (_backdrop != null) _backdrop.enabled = true;
        if (_leaf != null) _leaf.gameObject.SetActive(false);
        if (_blocker != null) _blocker.SetActive(false);
    }

    private void Pose(float time, bool forward)
    {
        // 0 = leaf lying on the right page, 1 = lying on the left page.
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time));
        if (!forward) t = 1f - t;

        bool onRight = t < 0.5f;
        float fold = Mathf.Abs(Mathf.Cos(t * Mathf.PI));
        float lift = Mathf.Sin(t * Mathf.PI);

        _leaf.pivot = new Vector2(onRight ? 0f : 1f, 0.5f); // hinge stays on the spine
        _leaf.anchoredPosition = Vector2.zero;
        _leaf.localScale = new Vector3(fold, 1f + 0.04f * lift, 1f);
        _shade.color = new Color(0.23f, 0.16f, 0.09f, 0.35f * lift);
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }
}
