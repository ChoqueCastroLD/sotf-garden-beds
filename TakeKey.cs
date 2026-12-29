using Sons.Gameplay.Grabber;
using UnityEngine;

namespace GardenBeds;

// The "take" key (E) for our own prompts. The game's own "take" only counts a quick tap: held a little longer than 0.39 s
// it does nothing at all. Here any press is as good, once the key comes up again.
static class TakeKey
{
    static int _frame = -9;
    static bool _was, _ours;

    // Asked every frame a prompt of ours is up. A press that began before it was, for the log that lay there or a menu,
    // isn't for us.
    public static bool Pressed()
    {
        var take = Sons.Input.InputSystem.InputMapping.@default.Take;
        // (One press is one answer, however many ask in a frame.)
        if (!take.enabled || _frame == Time.frameCount) return false;
        bool down = take.IsPressed(), begun = take.WasPressedThisFrame();
        if (Time.frameCount - _frame > 1) { _was = down && !begun; _ours = false; }
        _frame = Time.frameCount;
        if (down && !_was) _ours = true;
        // (Down and up again within one frame counts, too.)
        var done = !down && (_ours || begun && !_was);
        if (!down) _ours = false;
        _was = down;
        return done;
    }

    // The game has something under the key that can be picked up: it goes first, or one press does both. (It takes it as the
    // key goes down, and has nothing there a frame later: for a moment longer the key is still meant for that.)
    static float _until = -1;

    public static bool Busy
    {
        get
        {
            if (Grabber.FocusedItemGO is var go && go && go.GetComponentInParent<Sons.Gameplay.PickUp>()) _until = Time.time + 0.25f;
            return Time.time < _until;
        }
    }
}
