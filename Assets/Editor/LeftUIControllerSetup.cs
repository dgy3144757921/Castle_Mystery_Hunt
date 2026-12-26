using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

/// <summary>左手近距离抓取优先，远距离物体和密码锁共用原有射线。</summary>
public static class LeftUIControllerSetup
{
    public const string ScenePath = CombinationLockBuilder.ScenePath;
    public const string LeftControllerPath = "XR Origin (XR Rig)/Camera Offset/Left Controller";
    public const string TemplateName = "Left Ray Controller";
    public const string UIControllerName = "Left UI Controller";

    [MenuItem("Tools/古堡寻秘/配置左手 UI Controller", false, 11)]
    public static void SetupMenu() => Configure(false);
    public static void SetupFromCommandLine() => Configure(true);

    static void Configure(bool batch) =>
        CombinationLockBuilder.RunOnMain(batch, "UI-Ctrl", () => (Setup(), true));

    public static GameObject Setup()
    {
        var left = GameObject.Find(LeftControllerPath);
        if (!left) throw new InvalidOperationException("找不到 " + LeftControllerPath);
        var direct = left.GetComponent<XRDirectInteractor>();
        var ray = left.transform.Find(TemplateName)?.GetComponent<XRRayInteractor>();
        var body = left.GetComponent<Rigidbody>();
        var trigger = left.GetComponent<CapsuleCollider>();
        if (!direct || !ray || !body || !trigger || !ray.GetComponentInParent<XRBaseController>(true))
            throw new InvalidOperationException("请检查左手的直接抓取、射线、控制器、刚体和触发器。");

        Undo.RegisterFullObjectHierarchyUndo(left, "配置左手交互");
        var old = left.transform.Find(UIControllerName);
        if (old) old.gameObject.SetActive(false);
        ray.gameObject.SetActive(true);
        ray.enabled = true;
        ray.maxRaycastDistance = 3.2f;
        ray.enableUIInteraction = true;
        ray.hitClosestOnly = true;
        ray.raycastMask = Physics.DefaultRaycastLayers;
        ray.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
        ray.allowAnchorControl = false;
        ray.useForceGrab = false;
        ray.interactionLayers = ray.interactionLayers.value | InteractionLayerMask.GetMask("Default", "Grab", "Socket");

        body.isKinematic = true;
        body.useGravity = false;
        trigger.enabled = true;
        trigger.isTrigger = true;
        direct.enabled = true;
        direct.interactionLayers = direct.interactionLayers.value | InteractionLayerMask.GetMask("Grab");
        if (!left.TryGetComponent(out XRInteractionGroup group)) group = Undo.AddComponent<XRInteractionGroup>(left);
        group.enabled = true;
        group.startingGroupMembers = new List<Object> { direct, ray };
        Debug.Log(Report(), left);
        return ray.gameObject;
    }

    public static string Report()
    {
        var left = GameObject.Find(LeftControllerPath);
        if (!left) return "[UI-Ctrl] 缺少左手控制器。";
        var ray = left.transform.Find(TemplateName)?.GetComponent<XRRayInteractor>();
        if (!ray) return "[UI-Ctrl] 缺少左手主射线。";
        var old = left.transform.Find(UIControllerName);
        var members = left.GetComponent<XRInteractionGroup>()?.startingGroupMembers;
        bool nearFirst = members != null && members.Count >= 2 &&
            members[0] == left.GetComponent<XRDirectInteractor>() && members[1] == ray;
        return $"[UI-Ctrl] {ray.name} 射程 {ray.maxRaycastDistance:F1} m，UI {ray.enableUIInteraction}，" +
               $"最近命中 {ray.hitClosestOnly}，层掩码 {ray.raycastMask.value}，近抓优先 {nearFirst}，" +
               $"旧射线启用 {old && old.gameObject.activeSelf}。";
    }
}
