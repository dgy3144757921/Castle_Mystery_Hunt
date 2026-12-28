using UnityEngine;

/// <summary>没有头显时，通过准星操作同一组画、XR 插槽、门把手和键盘。</summary>
[RequireComponent(typeof(CastleRig))]
public class DesktopActions : MonoBehaviour
{
    [SerializeField] Camera view;
    [SerializeField] PaintingDoorUnlock gallery;
    [SerializeField] FinalDoorUnlock exitDoor;
    [SerializeField] CombinationLock keypad;
    [SerializeField] PlayerAttributes player;
    [SerializeField, Min(1f)] float reach = 2.45f;

    CastleRig rig;
    XRButtonInteractable[] keys;
    public string Prompt { get; private set; } = "";
    public bool InReach { get; private set; }

    void Start()
    {
        rig = GetComponent<CastleRig>();
        enabled = rig.Desktop;
        keys = keypad.GetComponentsInChildren<XRButtonInteractable>();
    }

    void Update()
    {
        if (!rig.CanLook || player.InputLocked)
        {
            Prompt = "";
            InReach = false;
            return;
        }
        Aim(Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0),
            Input.GetKeyDown(KeyCode.Q) || Input.GetMouseButtonDown(1));
        if (CanType())
        {
            foreach (var key in keys)
                if (Input.GetKeyDown(KeyCode.Alpha0 + key.KeyValue) ||
                    Input.GetKeyDown(KeyCode.Keypad0 + key.KeyValue))
                    key.TryPress();
            if (Input.GetKeyDown(KeyCode.Backspace)) keypad.ClearInput();
        }
    }

    // 数字键和鼠标一样，不能隔着宴会厅的墙输入。只忽略面板自身的 UI 层。
    bool CanType()
    {
        if (!keypad.IsLocked || gallery.CarriedIndex >= 0 || !Facing(keypad.transform, .55f)) return false;
        int walls = Physics.DefaultRaycastLayers & ~(1 << keypad.gameObject.layer);
        return !Physics.Linecast(view.transform.position, keypad.transform.position, walls, QueryTriggerInteraction.Ignore);
    }

    bool CanPull(Transform handle)
    {
        if (!Facing(handle, .84f)) return false;
        return !Physics.Linecast(view.transform.position, handle.position, out var hit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(handle);
    }

    bool Facing(Transform target, float alignment)
    {
        Vector3 delta = target.position - view.transform.position;
        return delta.sqrMagnitude <= reach * reach && Vector3.Dot(view.transform.forward, delta.normalized) > alignment;
    }

    public void Aim(bool use, bool cancel)
    {
        Prompt = "";
        InReach = false;
        if (player.InputLocked || rig.JournalOpen) return;
        int carried = gallery.CarriedIndex;
        if (carried >= 0)
        {
            Carry(carried, use, cancel);
            return;
        }

        var ray = new Ray(view.transform.position, view.transform.forward);
        if (Physics.Raycast(ray, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            var target = hit.collider.transform;
            if (target.TryGetComponent<XRButtonInteractable>(out var key))
            {
                InReach = keypad.IsLocked;
                Prompt = InReach ? "输入数字" : "密码已确认";
                if (use && InReach) key.TryPress();
                return;
            }
            for (int i = 0; i < gallery.PaintingCount; i++)
            {
                if (!target.IsChildOf(gallery.GetPainting(i)) || !gallery.CanCarry(i)) continue;
                InReach = true;
                Prompt = i == 0 ? "拾起《暮月》" : "拾起《初阳》";
                if (use) gallery.TryBeginCarry(i);
                return;
            }
        }
        if (NearHandles(gallery, use, "将日月双画归位")) return;
        NearHandles(exitDoor, use, !gallery.IsUnlocked ? "先让日月双画归位" :
            !exitDoor.IsCodeEntered ? "在右侧锁盘输入三位密码" : "还需收集刻时金币");
    }

    bool NearHandles(HingedDoorPuzzle door, bool use, string locked)
    {
        if (!CanPull(door.GetHandle(0)) && !CanPull(door.GetHandle(1))) return false;
        if (door.GetDoorAngle(0) > 55f && door.GetDoorAngle(1) > 55f) return false;
        InReach = door.IsUnlocked;
        Prompt = InReach ? "拉开双扇门" : locked;
        if (use && InReach)
        {
            door.TryOpenDoor(0);
            door.TryOpenDoor(1);
        }
        return true;
    }

    void Carry(int index, bool use, bool cancel)
    {
        if (cancel) { gallery.DropCarried(); return; }
        var picture = gallery.GetPainting(index);
        var socket = gallery.GetSocket(index);
        var eye = view.transform;
        bool aligned = Facing(socket, .935f) &&
            (!Physics.Linecast(eye.position, socket.position, out var hit, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(picture));
        if (aligned)
        {
            gallery.MoveCarried(socket.position + socket.forward * .12f, socket.rotation);
            InReach = gallery.CanSeat(index, index);
            Prompt = "嵌入画框";
            if (use) gallery.TrySeat(index, index);
        }
        else
        {
            gallery.MoveCarried(eye.TransformPoint(.48f, -.44f, .88f),
                eye.rotation * Quaternion.Euler(18, 212, -8));
            Prompt = index == 0 ? "将《暮月》挂到月纹画框" : "将《初阳》挂到日纹画框";
        }
    }
}
