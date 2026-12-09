using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PortalManager
{
    private const float FrontCameraClearance = 0.045f;
    private const float MinPlayerClearance = 0.005f;

    private static readonly Dictionary<string, PortalGateway> PortalsById = new();
    private static readonly List<PortalGateway> ActivePortalsList = new();
    private static readonly HashSet<int> PortalCameraIds = new();
    private static readonly Plane[] FrustumPlanes = new Plane[6];
    private static readonly List<Renderer> HiddenRenderers = new(16);
    private static readonly PortalTravellerVisual TravellerVisual = new();

    private static PortalManagerRunner runner;
    private static PlayerController trackedPlayer;
    private static Vector3 prevPlayerPos;
    private static bool hasPrevPlayerPos;
    private static int lastSteppedFrame = -1;
    private static bool isRenderingAnyPortal;
    private static Camera activePortalRenderCamera;
    private static bool activePortalUsedObliqueClip;
    private static bool hasPrewarmed;

    private sealed class PortalManagerRunner : MonoBehaviour
    {
        private void Start()
        {
            if (SceneStreamer.Instance == null)
                Prewarm();
        }

        private void LateUpdate()
        {
            UpdateManager();
        }
    }

    public static IReadOnlyList<PortalGateway> ActivePortals => ActivePortalsList;
    public static PlayerController TrackedPlayer => trackedPlayer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        ActivePortalsList.Clear();
        PortalsById.Clear();
        PortalCameraIds.Clear();
        runner = null;
        trackedPlayer = null;
        hasPrevPlayerPos = false;
        lastSteppedFrame = -1;
        isRenderingAnyPortal = false;
        activePortalRenderCamera = null;
        activePortalUsedObliqueClip = false;
        hasPrewarmed = false;
        PortalObliqueDepthFix.ReleaseResources();
        UnhookPipeline();
        HookPipeline();
    }

    internal static void SetActivePortalObliqueScope(Camera cam, bool usedObliqueClip)
    {
        activePortalRenderCamera = usedObliqueClip ? cam : null;
        activePortalUsedObliqueClip = usedObliqueClip && cam != null;
    }

    public static bool IsPortalCamera(Camera cam)
    {
        return cam != null && PortalCameraIds.Contains(cam.GetInstanceID());
    }

    internal static void RegisterPortalCamera(Camera cam)
    {
        if (cam != null)
            PortalCameraIds.Add(cam.GetInstanceID());
    }

    internal static void UnregisterPortalCamera(Camera cam)
    {
        if (cam != null)
            PortalCameraIds.Remove(cam.GetInstanceID());
    }

    public static void Prewarm()
    {
        if (!Application.isPlaying || hasPrewarmed) return;
        hasPrewarmed = true;

        EnsureRunner();

        var svcs = Resources.LoadAll<ShaderVariantCollection>("");
        for (int i = 0; i < svcs.Length; i++)
        {
            if (svcs[i] != null && !svcs[i].isWarmedUp)
                svcs[i].WarmUp();
        }

        if (trackedPlayer == null)
            trackedPlayer = Object.FindFirstObjectByType<PlayerController>();

        if (trackedPlayer != null)
        {
            TravellerVisual.Prewarm(trackedPlayer);
            trackedPlayer.CameraModeController?.Prewarm();
        }

        Camera mainCam = Camera.main;
        for (int i = 0; i < ActivePortalsList.Count; i++)
            ActivePortalsList[i]?.PrewarmResources(mainCam);

        if (mainCam != null && ActivePortalsList.Count > 0)
            WarmupPortalRenderPipeline(mainCam);
    }

    private static void WarmupPortalRenderPipeline(Camera mainCam)
    {
        var tempRt = new RenderTexture(16, 16, 16, RenderTextureFormat.DefaultHDR)
        {
            hideFlags = HideFlags.DontSave
        };
        tempRt.Create();

        var camGo = new GameObject("PortalWarmupCam") { hideFlags = HideFlags.HideAndDontSave };
        var tempCam = camGo.AddComponent<Camera>();
        tempCam.enabled = false;
        tempCam.cameraType = CameraType.Game;
        tempCam.allowHDR = true;
        tempCam.allowMSAA = false;
        tempCam.targetTexture = tempRt;
        tempCam.cullingMask = mainCam.cullingMask;
        tempCam.transform.SetPositionAndRotation(mainCam.transform.position, mainCam.transform.rotation);

        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderShadows = false;
        data.renderPostProcessing = false;
        data.antialiasing = AntialiasingMode.None;
        data.requiresColorOption = CameraOverrideOption.UsePipelineSettings;
        data.requiresDepthOption = CameraOverrideOption.UsePipelineSettings;

        VolumetricFogRendererFeature.RegisterFogCamera(tempCam);
        RegisterPortalCamera(tempCam);
        PortalObliqueDepthFix.PrewarmShader();

        isRenderingAnyPortal = true;
        SetActivePortalObliqueScope(tempCam, true);
        try
        {
            RenderPipeline.SubmitRenderRequest(tempCam, new UniversalRenderPipeline.SingleCameraRequest { destination = tempRt });
        }
        finally
        {
            SetActivePortalObliqueScope(null, false);
            isRenderingAnyPortal = false;
            UnregisterPortalCamera(tempCam);
            VolumetricFogRendererFeature.UnregisterFogCamera(tempCam);
            tempCam.targetTexture = null;
            tempRt.Release();
            Object.Destroy(tempRt);
            Object.Destroy(camGo);
        }
    }

    private static void EnsureRunner()
    {
        if (!Application.isPlaying || runner != null) return;
        var go = new GameObject("PortalManagerRunner") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(go);
        runner = go.AddComponent<PortalManagerRunner>();
    }

    public static void Register(PortalGateway portal)
    {
        if (portal == null) return;

        if (!ActivePortalsList.Contains(portal))
            ActivePortalsList.Add(portal);

        EnsureRunner();
        HookPipeline();

        if (!string.IsNullOrEmpty(portal.PortalId))
            PortalsById[portal.PortalId] = portal;

        AutoLink(portal);
    }

    public static void Unregister(PortalGateway portal)
    {
        if (portal == null) return;

        if (!string.IsNullOrEmpty(portal.PortalId) && PortalsById.TryGetValue(portal.PortalId, out var existing) && existing == portal)
            PortalsById.Remove(portal.PortalId);

        ActivePortalsList.Remove(portal);

        if (ActivePortalsList.Count == 0)
        {
            UnhookPipeline();
            PortalCameraController.UnhookBrain();
            SceneEnvironmentManager.SetProximityBlend(null, 0f);
            if (trackedPlayer != null)
                trackedPlayer.CameraModeController?.SetNearPortalClip(false, Camera.main);

            TravellerVisual.Deactivate();
            PortalObliqueDepthFix.ReleaseResources();
            trackedPlayer = null;
            hasPrevPlayerPos = false;
            lastSteppedFrame = -1;
        }
    }

    public static PortalGateway GetPortalById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        PortalsById.TryGetValue(id, out var portal);
        return portal;
    }

    private static void HookPipeline()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        VolumetricFogRendererFeature.OnAddCameraPasses -= OnAddCameraPasses;
        VolumetricFogRendererFeature.OnAddCameraPasses += OnAddCameraPasses;
        PortalCameraController.HookBrain();
    }

    private static void UnhookPipeline()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        VolumetricFogRendererFeature.OnAddCameraPasses -= OnAddCameraPasses;
    }

    private static void OnAddCameraPasses(ScriptableRenderer renderer, Camera cam)
    {
        if (isRenderingAnyPortal && activePortalUsedObliqueClip && cam != null && cam == activePortalRenderCamera)
            PortalObliqueDepthFix.EnqueuePasses(renderer);
    }

    public static void UpdateManager()
    {
        if (lastSteppedFrame == Time.frameCount) return;
        lastSteppedFrame = Time.frameCount;

        if (trackedPlayer == null)
        {
            trackedPlayer = Object.FindFirstObjectByType<PlayerController>();
            hasPrevPlayerPos = false;
            if (trackedPlayer == null) return;
        }

        Vector3 currPos = trackedPlayer.transform.position;
        if (!hasPrevPlayerPos)
        {
            prevPlayerPos = currPos;
            hasPrevPlayerPos = true;
            TravellerVisual.Sync(trackedPlayer, null, 1f, ActivePortalsList);
            return;
        }

        if (PortalCameraController.IsSplitActive)
        {
            PortalGateway entry = PortalCameraController.SplitEntry;
            PortalGateway exit = PortalCameraController.SplitExit;

            if (entry == null || exit == null || !entry.IsOpen || !exit.IsOpen)
            {
                PortalCameraController.CompleteSplit(Camera.main);
            }
            else if (TryDetectDirectionalCross(exit, prevPlayerPos, currPos, PortalCameraController.SplitExitSide, out Vector3 exitCurrLocal))
            {
                PortalCameraController.CancelSplit(exitCurrLocal);
            }
            else
            {
                for (int i = 0; i < ActivePortalsList.Count; i++)
                {
                    var p = ActivePortalsList[i];
                    if (p == null || p == exit || !p.IsOpen || (p.LinkedPortal == null && !p.LoadSingleSceneOnEnter)) continue;
                    if (Time.time - p.LastTeleportTime < p.TeleportCooldown) continue;

                    if (TryDetectCross(p, prevPlayerPos, currPos, out float side, out Vector3 currLocal))
                    {
                        PortalCameraController.CompleteSplit(Camera.main);
                        if (p.LoadSingleSceneOnEnter) p.TriggerSingleSceneTransition();
                        else BeginCross(p, trackedPlayer, side, currLocal);
                        break;
                    }
                }
            }

            if (PortalCameraController.IsSplitActive)
                PortalCameraController.UpdateSplitGhost();
        }
        else
        {
            for (int i = 0; i < ActivePortalsList.Count; i++)
            {
                var p = ActivePortalsList[i];
                if (p == null || !p.IsOpen || (p.LinkedPortal == null && !p.LoadSingleSceneOnEnter)) continue;
                if (Time.time - p.LastTeleportTime < p.TeleportCooldown) continue;

                if (TryDetectCross(p, prevPlayerPos, currPos, out float side, out Vector3 currLocal))
                {
                    if (p.LoadSingleSceneOnEnter) p.TriggerSingleSceneTransition();
                    else BeginCross(p, trackedPlayer, side, currLocal);
                    break;
                }
            }
        }

        prevPlayerPos = trackedPlayer.transform.position;
        TravellerVisual.Sync(trackedPlayer, PortalCameraController.IsSplitActive ? PortalCameraController.SplitExit : null, PortalCameraController.SplitExitSide, ActivePortalsList);
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (isRenderingAnyPortal) return;

        bool isSceneCam = cam.cameraType == CameraType.SceneView;
        bool isMainGameCam = !isSceneCam && cam == Camera.main && cam.targetTexture == null;
        if (!isMainGameCam && !isSceneCam) return;

        bool updateProximity = Application.isPlaying && isMainGameCam;
        float bestRawT = 0f;
        string bestDestScene = null;

        GeometryUtility.CalculateFrustumPlanes(cam, FrustumPlanes);

        for (int i = 0; i < ActivePortalsList.Count; i++)
        {
            var p = ActivePortalsList[i];
            if (p == null) continue;

            if (!p.IsOpen || p.LinkedPortal == null || p.PortalRenderer == null || !p.PortalRenderer.enabled)
            {
                if (updateProximity) p.SetProximityFlatten(0f);
                continue;
            }

            if (cam == p.PortalCamera) continue;

            bool isSplitEntry = updateProximity && PortalCameraController.IsSplitActive && PortalCameraController.SplitEntry == p;
            if (updateProximity)
            {
                bool inCooldown = !isSplitEntry && (Time.time - p.LastTeleportTime < p.TeleportCooldown);
                float rawT = inCooldown ? 0f : p.EvaluateCameraProximity(cam.transform, isSplitEntry);
                p.SetProximityFlatten(Mathf.SmoothStep(0f, 1f, rawT));
                if (rawT > bestRawT)
                {
                    bestRawT = rawT;
                    bestDestScene = p.DestinationSceneName;
                }
            }

            if (!isSplitEntry)
            {
                float sqrDist = (cam.transform.position - p.transform.position).sqrMagnitude;
                if (sqrDist > p.MaxRenderDistance * p.MaxRenderDistance) continue;
                if (!GeometryUtility.TestPlanesAABB(FrustumPlanes, p.PortalRenderer.bounds)) continue;
            }

            isRenderingAnyPortal = true;
            try
            {
                p.RenderPortalView(cam, isSplitEntry);
            }
            finally
            {
                isRenderingAnyPortal = false;
            }
        }

        if (updateProximity)
        {
            if (bestRawT > 0.0001f && !string.IsNullOrEmpty(bestDestScene))
            {
                float s = Mathf.SmoothStep(0f, 1f, bestRawT);
                SceneEnvironmentManager.SetProximityBlend(bestDestScene, s * s);
            }
            else
            {
                SceneEnvironmentManager.SetProximityBlend(null, 0f);
            }
        }
    }

    public static void HideAllPortalRenderers()
    {
        HiddenRenderers.Clear();
        for (int i = 0; i < ActivePortalsList.Count; i++)
        {
            var p = ActivePortalsList[i];
            if (p != null && p.PortalRenderer != null && p.PortalRenderer.enabled)
            {
                p.PortalRenderer.enabled = false;
                HiddenRenderers.Add(p.PortalRenderer);
            }
        }
    }

    public static void RestorePortalRenderers()
    {
        for (int i = 0; i < HiddenRenderers.Count; i++)
        {
            if (HiddenRenderers[i] != null)
                HiddenRenderers[i].enabled = true;
        }
        HiddenRenderers.Clear();
    }

    private static void BeginCross(PortalGateway entry, PlayerController player, float entrySide, Vector3 currLocal)
    {
        PortalGateway exit = entry.LinkedPortal;
        if (player == null || exit == null) return;

        bool mirror = entry.MirrorForward;
        float exitSide = mirror ? entrySide : -entrySide;

        Vector3 outLocal = PortalGateway.MapLocal(currLocal, mirror);
        if (outLocal.z * exitSide < MinPlayerClearance)
            outLocal.z = exitSide * MinPlayerClearance;

        Vector3 targetPos = exit.transform.TransformPoint(outLocal);
        Quaternion rotDelta = PortalGateway.GetRotationDelta(entry, exit, mirror);
        Quaternion targetRot = rotDelta * player.transform.rotation;

        entry.SetLastTeleportTime(Time.time);
        exit.SetLastTeleportTime(Time.time);

        Transform camT = player.CameraTransform;
        var camMode = player.CameraModeController;
        bool shouldSplit = camT != null && camMode != null &&
                           entry.transform.InverseTransformPoint(camT.position).z * entrySide > 0f;

        if (shouldSplit)
        {
            PortalCameraController.BeginSplit(entry, exit, player, entrySide, exitSide, mirror, targetPos, targetRot, rotDelta);
        }
        else
        {
            Vector3 camOutLocal = camT != null ? PortalGateway.MapLocal(entry.transform.InverseTransformPoint(camT.position), mirror) : outLocal;
            float minZ = Mathf.Max(FrontCameraClearance, exit.ExitClearance);
            if (camOutLocal.z * exitSide < minZ)
                camOutLocal.z = exitSide * minZ;

            Vector3 targetCamPos = exit.transform.TransformPoint(camOutLocal);
            Quaternion targetCamRot = camT != null ? rotDelta * camT.rotation : targetRot;
            player.Teleport(targetPos, targetRot, targetCamPos, targetCamRot);
            PortalGateway.SwitchZoneEnvironment(entry, exit);
        }

        SceneStreamer.Instance?.RefreshZonesForPosition(targetPos);
        entry.PlayTeleportAudioAndEvent(targetPos);
        if (!shouldSplit)
            TriggerPassThroughClose(entry, exit);
    }

    internal static void TriggerPassThroughClose(PortalGateway entry, PortalGateway exit)
    {
        if (entry != null && entry.CloseAfterPassThrough)
        {
            if (exit != null && entry.SyncStateWithLinked)
            {
                SaveManager.SetPortalOpenState(entry.PortalId, false, entry.gameObject.scene.name, markConsumedClosed: true);
                SaveManager.SetPortalOpenState(exit.PortalId, false, exit.gameObject.scene.name, markConsumedClosed: true);
                exit.Close();
            }
            else
            {
                entry.NotifyPassThroughCompleted();
            }
        }

        if (exit != null && exit.CloseAfterPassThrough &&
            exit.CurrentState != PortalState.Closed && exit.CurrentState != PortalState.Closing)
        {
            exit.NotifyPassThroughCompleted();
        }
    }

    private static bool TryDetectCross(PortalGateway portal, Vector3 prevWorld, Vector3 currWorld, out float entrySide, out Vector3 currLocal)
    {
        Vector3 prevLocal = portal.transform.InverseTransformPoint(prevWorld);
        currLocal = portal.transform.InverseTransformPoint(currWorld);
        entrySide = Mathf.Abs(prevLocal.z) > 0.0001f ? Mathf.Sign(prevLocal.z) : 1f;

        bool crossed = (prevLocal.z < 0f && currLocal.z >= 0f) || (prevLocal.z > 0f && currLocal.z <= 0f);
        if (!crossed) return false;

        return IsWithinAperture(portal, prevLocal, currLocal);
    }

    private static bool TryDetectDirectionalCross(PortalGateway portal, Vector3 prevWorld, Vector3 currWorld, float fromSide, out Vector3 currLocal)
    {
        Vector3 prevLocal = portal.transform.InverseTransformPoint(prevWorld);
        currLocal = portal.transform.InverseTransformPoint(currWorld);

        if (prevLocal.z * fromSide <= 0f || currLocal.z * fromSide > 0f)
            return false;

        return IsWithinAperture(portal, prevLocal, currLocal);
    }

    private static bool IsWithinAperture(PortalGateway portal, Vector3 prevLocal, Vector3 currLocal)
    {
        float dz = currLocal.z - prevLocal.z;
        if (Mathf.Abs(dz) < 0.00001f) return false;

        Vector3 hit = Vector3.Lerp(prevLocal, currLocal, Mathf.Clamp01(-prevLocal.z / dz));
        return portal.IsLocalPlanePointInsideAperture(hit);
    }

    private static void AutoLink(PortalGateway portal)
    {
        if (!string.IsNullOrEmpty(portal.TargetPortalId) && PortalsById.TryGetValue(portal.TargetPortalId, out var target) && target != null && target != portal)
        {
            portal.SetLinkedPortal(target);
            if (target.LinkedPortal == null && !string.IsNullOrEmpty(target.TargetPortalId) && target.TargetPortalId == portal.PortalId)
                target.SetLinkedPortal(portal);
        }

        foreach (var kvp in PortalsById)
        {
            var other = kvp.Value;
            if (other != null && other != portal && !string.IsNullOrEmpty(portal.PortalId) && other.TargetPortalId == portal.PortalId)
            {
                other.SetLinkedPortal(portal);
                if (portal.LinkedPortal == null && !string.IsNullOrEmpty(portal.TargetPortalId) && portal.TargetPortalId == other.PortalId)
                    portal.SetLinkedPortal(other);
            }
        }
    }
}
