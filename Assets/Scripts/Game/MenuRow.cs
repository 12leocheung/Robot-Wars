using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>One line of a menu: a button, or a setting that is changed with left / right, the arrows or a click.</summary>
public class MenuRow : Selectable, IPointerClickHandler, ISubmitHandler
{
    private Text value;
    private Image back, stripe;
    private Func<string> read;
    private Action<int> change;
    private Action press;
    private Color tint;

    public static MenuRow Setting(Transform parent, Vector2 pos, Vector2 size, string label, Func<string> read, Action<int> change)
    {
        MenuRow r = Base(parent, pos, size, label, ArenaUI.DarkSteel, TextAnchor.MiddleLeft, 26);
        r.read = read;
        r.change = change;
        ArenaUI.Pic("ValueSlot", r.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(size.x * 0.48f, size.y - 14f), ArenaUI.Slot, new Color(0.10f, 0.10f, 0.11f));
        r.value = ArenaUI.Label("Value", r.transform, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-14f - size.x * 0.24f, 0f), new Vector2(size.x * 0.4f, size.y), 24, TextAnchor.MiddleCenter, ArenaUI.Amber, "");
        for (int s = -1; s <= 1; s += 2)
            ArenaUI.Label("Arrow", r.transform, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-14f - size.x * 0.24f + s * size.x * 0.215f, 0f), new Vector2(30f, size.y), 26, TextAnchor.MiddleCenter, ArenaUI.Bone, s < 0 ? "<" : ">");
        r.Refresh();
        return r;
    }

    public static MenuRow Button(Transform parent, Vector2 pos, Vector2 size, string label, Action press, Color tint)
    {
        MenuRow r = Base(parent, pos, size, label, tint, TextAnchor.MiddleCenter, 32);
        r.press = press;
        return r;
    }

    static MenuRow Base(Transform parent, Vector2 pos, Vector2 size, string label, Color tint, TextAnchor align, int font)
    {
        Image img = ArenaUI.Pic("Row_" + label, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, ArenaUI.Slot, tint);
        img.raycastTarget = true;
        MenuRow r = img.gameObject.AddComponent<MenuRow>();
        r.transition = Transition.None;
        r.back = img;
        r.tint = tint;
        r.stripe = ArenaUI.Pic("Stripe", img.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(5f, 0f), new Vector2(14f, size.y - 8f), ArenaUI.HazardStripe, Color.white);
        ArenaUI.Label("Label", img.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(align == TextAnchor.MiddleLeft ? 32f : 0f, 0f), new Vector2(size.x, size.y), font, align, ArenaUI.Bone, label);
        r.Highlight(false);
        return r;
    }

    public void Refresh() { if (value != null && read != null) value.text = read(); }

    void Highlight(bool on)
    {
        if (back != null) back.color = on ? Color.Lerp(tint, Color.white, 0.28f) : tint;
        if (stripe != null) stripe.enabled = on;
    }

    void Step(int by)
    {
        if (change == null) return;
        change(by);
        GameAudio.Flat("tick", 0.7f, 1.2f);
        Refresh();
    }

    public override void OnSelect(BaseEventData e) { base.OnSelect(e); Highlight(true); GameAudio.Flat("tick", 0.35f); }
    public override void OnDeselect(BaseEventData e) { base.OnDeselect(e); Highlight(false); }
    public override void OnPointerEnter(PointerEventData e) { base.OnPointerEnter(e); Select(); }

    public override void OnMove(AxisEventData e)
    {
        if (change != null && (e.moveDir == MoveDirection.Left || e.moveDir == MoveDirection.Right)) Step(e.moveDir == MoveDirection.Right ? 1 : -1);
        else base.OnMove(e);
    }

    public void OnSubmit(BaseEventData e)
    {
        if (press != null) { GameAudio.Flat("select", 0.7f); press(); } else Step(1);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left) return;
        if (press != null) { GameAudio.Flat("select", 0.7f); press(); return; }
        Vector2 local;
        RectTransform rt = (RectTransform)transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out local);
        // The value box is on the right; its left third steps back.
        Step(local.x > rt.rect.width * 0.5f && local.x < rt.rect.width * 0.69f ? -1 : 1);
    }
}
