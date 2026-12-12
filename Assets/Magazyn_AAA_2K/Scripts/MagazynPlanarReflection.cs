using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Seiko.Magazyn2K
{
    /// <summary>
    /// Real-time HDR Planar Reflection controller for Unity 6 URP (RenderGraph-safe, zero invertCulling!).
    /// Uses proper right-handed mirrored orientation (F' = S*F, U' = -S*U, det = +1) so triangles
    /// never invert and Unity 6 URP Forward+ renders skylight, hanging lamp, corridor LEDs, and walls
    /// crisply into wet floor puddles both in Edit Mode and Play Mode.
    /// </summary>
    [ExecuteAlways]
    public class MagazynPlanarReflection : MonoBehaviour
    {
        public enum Slot { InteriorRoom = 0, ExteriorCourtyard = 1 }

        public Slot reflectionSlot = Slot.InteriorRoom;
        public float planeY = 0.963f;
        [Range(0.25f, 1.0f)] public float resolutionScale = 0.65f;
        public float clipPlaneOffset = 0.04f;
        public LayerMask reflectLayers = ~0;
        public bool renderShadows = false;
        public float maxCameraDistance = 65f;

        private Camera _reflCam;
        private RenderTexture _reflRT;
        private static bool _isRendering;

        private static readonly int InteriorTexId = Shader.PropertyToID("_InteriorPlanarReflTex");
        private static readonly int ExteriorTexId = Shader.PropertyToID("_ExteriorPlanarReflTex");
        private static readonly int InteriorReadyId = Shader.PropertyToID("_InteriorPlanarReflReady");
        private static readonly int ExteriorReadyId = Shader.PropertyToID("_ExteriorPlanarReflReady");
        private static readonly int RenderingFlagId = Shader.PropertyToID("_RenderingPlanarReflection");

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            Cleanup();
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        private void Cleanup()
        {
            Shader.SetGlobalFloat(reflectionSlot == Slot.InteriorRoom ? InteriorReadyId : ExteriorReadyId, 0f);
            if (_reflCam != null)
            {
                if (Application.isPlaying) Destroy(_reflCam.gameObject);
                else DestroyImmediate(_reflCam.gameObject);
                _reflCam = null;
            }
            if (_reflRT != null)
            {
                _reflRT.Release();
                if (Application.isPlaying) Destroy(_reflRT);
                else DestroyImmediate(_reflRT);
                _reflRT = null;
            }
        }

        private void EnsureCameraAndRT(Camera srcCam)
        {
            int w = Mathf.Clamp(Mathf.RoundToInt(srcCam.pixelWidth * resolutionScale), 256, 1920);
            int h = Mathf.Clamp(Mathf.RoundToInt(srcCam.pixelHeight * resolutionScale), 256, 1080);

            if (_reflRT == null || _reflRT.width != w || _reflRT.height != h)
            {
                if (_reflRT != null)
                {
                    _reflRT.Release();
                    if (Application.isPlaying) Destroy(_reflRT);
                    else DestroyImmediate(_reflRT);
                }
                _reflRT = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR)
                {
                    name = $"MagazynPlanarRefl_{reflectionSlot}_{w}x{h}",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                _reflRT.Create();
            }

            if (_reflCam == null)
            {
                var go = new GameObject($"__PlanarReflCam_{reflectionSlot}")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _reflCam = go.AddComponent<Camera>();
                _reflCam.enabled = false;
                var ucd = go.AddComponent<UniversalAdditionalCameraData>();
                ucd.renderPostProcessing = false;
                ucd.renderShadows = renderShadows;
                ucd.requiresColorOption = CameraOverrideOption.Off;
                ucd.requiresDepthOption = CameraOverrideOption.Off;
                ucd.antialiasing = AntialiasingMode.None;
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera srcCam)
        {
            if (_isRendering || srcCam == null)
                return;
            if (srcCam.cameraType == CameraType.Reflection || srcCam.cameraType == CameraType.Preview)
                return;
            if (srcCam.orthographic)
                return;

            // Only render if camera is reasonably near this zone and above the reflection plane
            Vector3 camPos = srcCam.transform.position;
            if (camPos.y < planeY - 0.1f)
                return;
            if (Vector3.Distance(camPos, transform.position) > maxCameraDistance)
                return;

            _isRendering = true;
            try
            {
                EnsureCameraAndRT(srcCam);

                _reflCam.CopyFrom(srcCam);
                _reflCam.cameraType = CameraType.Reflection;
                _reflCam.cullingMask = reflectLayers;
                _reflCam.targetTexture = _reflRT;
                _reflCam.allowHDR = true;
                _reflCam.allowMSAA = false;
                _reflCam.useOcclusionCulling = false;

                var ucd = _reflCam.GetComponent<UniversalAdditionalCameraData>();
                if (ucd != null)
                {
                    ucd.renderPostProcessing = false;
                    ucd.renderShadows = renderShadows;
                }

                // Proper det=+1 mirrored camera transform (NO invertCulling needed in Unity 6 RenderGraph!)
                Vector3 reflPos = new Vector3(camPos.x, 2f * planeY - camPos.y, camPos.z);
                Vector3 f = srcCam.transform.forward;
                Vector3 u = srcCam.transform.up;
                Vector3 reflFwd = new Vector3(f.x, -f.y, f.z);
                Vector3 reflUp = new Vector3(-u.x, u.y, -u.z);

                _reflCam.transform.SetPositionAndRotation(reflPos, Quaternion.LookRotation(reflFwd, reflUp));

                // Oblique near-clip plane right at the water plane so geometry under the floor never leaks
                Vector3 planePos = new Vector3(0f, planeY, 0f);
                Vector3 planeNormal = Vector3.up;
                Matrix4x4 viewMat = _reflCam.worldToCameraMatrix;
                Vector3 cpos = viewMat.MultiplyPoint(planePos + planeNormal * clipPlaneOffset);
                Vector3 cnormal = viewMat.MultiplyVector(planeNormal).normalized;
                Vector4 clipPlane = new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
                _reflCam.projectionMatrix = _reflCam.CalculateObliqueMatrix(clipPlane);

                Shader.SetGlobalFloat(RenderingFlagId, 1f);
#pragma warning disable 0618
                UniversalRenderPipeline.RenderSingleCamera(context, _reflCam);
#pragma warning restore 0618
                Shader.SetGlobalFloat(RenderingFlagId, 0f);

                if (reflectionSlot == Slot.InteriorRoom)
                {
                    Shader.SetGlobalTexture(InteriorTexId, _reflRT);
                    Shader.SetGlobalFloat(InteriorReadyId, 1f);
                }
                else
                {
                    Shader.SetGlobalTexture(ExteriorTexId, _reflRT);
                    Shader.SetGlobalFloat(ExteriorReadyId, 1f);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MagazynPlanarReflection] {ex.Message}");
            }
            finally
            {
                Shader.SetGlobalFloat(RenderingFlagId, 0f);
                _isRendering = false;
            }
        }
    }
}
