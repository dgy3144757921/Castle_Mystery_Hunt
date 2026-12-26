using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

/// <summary>合并场景后检查关卡是否仍可完成。菜单只读当前场景，不保存、不进入运行模式。</summary>
public static class CastleSceneCheck
{
    [MenuItem("Tools/古堡寻秘/检查主场景引用", false, 1)]
    public static void Check()
    {
        try
        {
            ValidateScene();
            Debug.Log("[CastleScene] PASS 入口、相机、角色、双画、门环、锁盘、金币、手记及出口引用完整。");
        }
        catch (Exception error)
        {
            Debug.LogError("[CastleScene] " + error.Message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    public static void RunFromCommandLine()
    {
        if (!Application.isBatchMode) return;
        EditorSceneManager.OpenScene(CombinationLockBuilder.ScenePath, OpenSceneMode.Single);
        Check();
    }

    static void ValidateScene()
    {
        var scene = SceneManager.GetActiveScene();
        Require(!EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.sceneCount == 1 &&
                scene.path == CombinationLockBuilder.ScenePath, "请在编辑模式下单独打开 Main 场景。");
        Require(EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled)?.path == scene.path,
            "请将 Main 设为构建列表中的第一个启用场景。");
        foreach (var obj in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(obj.gameObject) == 0,
                obj.name + " 上有丢失的脚本。");

        var rig = Single<CastleRig>();
        var player = Single<PlayerAttributes>();
        Require(Camera.main && Single<Camera>() == Camera.main && Camera.main.transform.IsChildOf(rig.transform),
            "应只启用 XR Origin 下的主相机。");
        Require(player.CompareTag("Player") && player.transform.IsChildOf(rig.transform) &&
                player.TryGetComponent<Collider>(out var body) && body.enabled, "检查玩家层级、标签和身体碰撞体。");
        var hands = new SerializedObject(rig).FindProperty("hands");
        Require(hands.arraySize == 2, "请按左、右顺序绑定两只手柄。");
        for (int i = 0; i < hands.arraySize; i++)
        {
            var hand = hands.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
            Require(hand && hand.transform.IsChildOf(rig.transform) &&
                    hand.GetComponentsInChildren<XRRayInteractor>(true).Any(r => r.enabled && r.enableUIInteraction) &&
                    hand.GetComponentInChildren<XRInteractorLineVisual>(true), $"请检查手柄 {i + 1} 的射线和界面交互。");
        }

        var gallery = Single<PaintingDoorUnlock>();
        var gate = Single<FinalDoorUnlock>();
        Require(gallery.PaintingCount == 2 && gallery.GetPainting(0) != gallery.GetPainting(1) &&
                gallery.GetSocket(0) != gallery.GetSocket(1), "需要两幅不同的画和两个不同的插槽。");
        for (int i = 0; i < 2; i++)
        {
            Require(gallery.GetPainting(i) && gallery.GetSocket(i), $"挂画组 {i + 1} 缺少画作或插槽。");
            Require(gallery.GetHandle(i) && gate.GetHandle(i), $"检查画廊与终门的第 {i + 1} 个门环。");
        }
        var coins = Object.FindObjectsByType<Coin>(FindObjectsSortMode.None);
        Require(coins.Length == 5 && coins.All(c => c.enabled && c.coinValue == 100) &&
                coins.Sum(c => c.coinValue) == gate.RequiredCoin, "五枚金币各计 100 分，终门目标须与总分一致。");
        var ending = Single<GameEnding>();
        Require(ending.playerAttributes == player, "出口与玩家未绑定到同一份角色属性。");

        var panel = Single<CombinationLock>();
        var hud = Single<CastleHUD>();
        Require(Reference(hud, "stereoOverlay") && Reference(hud, "endingShade") &&
                Reference(hud, "head") == Camera.main.transform, "检查头显界面的材质、结局遮罩和相机。");
        Require(panel.TryGetComponent<Canvas>(out var canvas) && canvas.worldCamera == Camera.main, "请检查锁盘事件相机。");
        Require(Reference(gate, "lockPanel") == panel && Reference(hud, "lockPanel") == panel &&
                Reference(Single<DesktopActions>(), "keypad") == panel, "请检查终门、界面和键鼠的锁盘引用。");
        Require(Reference(hud, "journal") && Reference(gate, "paintingDoor") == gallery &&
                Reference(gate, "playerAttributes") == player && Reference(ending, "finalDoor") == gate,
                "请检查手记、挂画、积分和终门之间的引用。");
    }

    static Object Reference(Component owner, string field) =>
        new SerializedObject(owner).FindProperty(field).objectReferenceValue;

    static T Single<T>() where T : Behaviour
    {
        var active = Object.FindObjectsByType<T>(FindObjectsSortMode.None).Where(c => c.enabled).ToArray();
        Require(active.Length == 1, $"需要一个启用的 {typeof(T).Name}，当前有 {active.Length} 个。");
        return active[0];
    }

    static void Require(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }
}
