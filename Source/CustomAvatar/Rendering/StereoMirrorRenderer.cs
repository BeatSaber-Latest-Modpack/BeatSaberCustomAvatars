//  Beat Saber Custom Avatars - Custom player models for body presence in Beat Saber.
//  Copyright © 2018-2026  Nicolas Gnyra and Beat Saber Custom Avatars Contributors
//
//  This library is free software: you can redistribute it and/or
//  modify it under the terms of the GNU Lesser General Public
//  License as published by the Free Software Foundation, either
//  version 3 of the License, or (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//  GNU Lesser General Public License for more details.
//
//  You should have received a copy of the GNU Lesser General Public License
//  along with this program.  If not, see <https://www.gnu.org/licenses/>.


using System;
using System.Linq;
using CustomAvatar.Avatar;
using CustomAvatar.Configuration;
using CustomAvatar.Logging;
using CustomAvatar.Rendering.Cameras;
using CustomAvatar.Utilities;
using JetBrains.Annotations;
using SiraUtil.Tools.FPFC;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using Zenject;

namespace CustomAvatar.Rendering
{
    // Planar mirror adapted from http://wiki.unity3d.com/index.php/MirrorReflection4 for stereo rendering and URP.
    //
    // The reflection is rendered from each eye of the active (HMD) camera through a frustum fitted to the mirror's corners
    // rather than the eye's own frustum, and the shader projects it back onto the plane with the same view-projection
    // matrix. What the mirror shows therefore only depends on where the eyes are, not where they look, and it stays put
    // for every camera that sees the mirror (Camera2, smooth camera), not just the one it was rendered for.
    //
    // Beat Saber 1.46.0 runs on URP, where OnWillRenderObject and Camera.current no longer exist and material changes made
    // inside RenderPipelineManager.beginCameraRendering are not picked up by that camera's draws. The reflection is rendered
    // with Camera.Render() in Application.onBeforeRender (outside the render loop, after tracking has updated) and bound to
    // the material right away.
    [RequireComponent(typeof(Renderer))]
    internal class StereoMirrorRenderer : MonoBehaviour
    {
        private const int kUserInterfaceLayer = 5;
        private const int kNonReflectedParticlesLayer = 19;
        private const float kMinEyeDistance = 0.001f;

        // the mirror is rendered at most at this multiple of the eye's resolution, for when it fills more than the view
        private const float kMaxRelativeResolution = 1.5f;

        private static readonly int kTexturePropertyId = Shader.PropertyToID("_ReflectionTex");
        private static readonly int kMatrixLeftPropertyId = Shader.PropertyToID("_ReflectionMatrixLeft");
        private static readonly int kMatrixRightPropertyId = Shader.PropertyToID("_ReflectionMatrixRight");
        private static readonly int kStereoPropertyId = Shader.PropertyToID("_ReflectionStereo");
        private static readonly int kStereoEyeIndexPropertyId = Shader.PropertyToID("unity_StereoEyeIndex");
        private static readonly int[] kValidAntiAliasingValues = { 1, 2, 4, 8 };

        private AssetLoader _assetLoader;
        private ActiveCameraManager _activeCameraManager;
        private Settings _settings;
        private IFPFCSettings _fpfcSettings;
        private ILogger<StereoMirrorRenderer> _logger;
        private bool? _lastStereoEnabled;
        private int _lastEyeHeight;
        private CommandBuffer _resetEyeIndexCommandBuffer;

        private Renderer _renderer;
        private Bounds _localBounds;
        private Material _material;
        private Camera _mirrorCamera;
        private RenderTexture _renderTexture;
        private int _antiAliasing = 2;
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private readonly Vector3[] _corners = new Vector3[4];

        public float renderScale { get; set; } = 1;

        /// <summary>
        /// The game's resolution scale. Only used on the desktop, the size of the eye textures already includes it.
        /// </summary>
        public float desktopResolutionScale { get; set; } = 1;

        public int antiAliasing
        {
            get => _antiAliasing;
            set
            {
                if (!kValidAntiAliasingValues.Contains(value))
                {
                    throw new ArgumentException("Antialiasing must be one of 1, 2, 4, or 8");
                }

                _antiAliasing = value;
            }
        }

        [Inject]
        [UsedImplicitly]
        private void Construct(ILogger<StereoMirrorRenderer> logger, AssetLoader assetLoader, ActiveCameraManager activeCameraManager, Settings settings, IFPFCSettings fpfcSettings)
        {
            _logger = logger;
            _fpfcSettings = fpfcSettings;
            _assetLoader = assetLoader;
            _activeCameraManager = activeCameraManager;
            _settings = settings;
        }

        protected void OnEnable()
        {
            _resetEyeIndexCommandBuffer ??= CreateResetEyeIndexCommandBuffer();

            Application.onBeforeRender += OnBeforeRender;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        protected void Start()
        {
            _renderer = GetComponent<Renderer>();
            _localBounds = GetComponent<MeshFilter>().sharedMesh.bounds;
            _material = new Material(_assetLoader.stereoMirrorShader);
            _material.SetTexture(kTexturePropertyId, Texture2D.blackTexture);
            _renderer.sharedMaterial = _material;

            CreateMirrorCamera();
        }

        protected void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;

            if (_renderer)
            {
                _renderer.forceRenderingOff = false;
            }

            ReleaseRenderTexture();
        }

        protected void OnDestroy()
        {
            if (_mirrorCamera)
            {
                Destroy(_mirrorCamera.gameObject);
            }

            if (_material)
            {
                Destroy(_material);
            }

            _resetEyeIndexCommandBuffer?.Release();
            _resetEyeIndexCommandBuffer = null;
        }

        private void OnBeforeRender()
        {
            if (!_mirrorCamera)
            {
                return;
            }

            ReleaseRenderTexture();

            CameraTracker current = _activeCameraManager.current;

            if (renderScale > 0 && current != null && current.camera != null && current.camera.isActiveAndEnabled)
            {
                _renderTexture = RenderForCamera(current.camera);
            }

            _material.SetTexture(kTexturePropertyId, _renderTexture != null ? _renderTexture : Texture2D.blackTexture);
        }

        // The reflection is shared by all cameras, so hide the mirror itself from those that shouldn't show it
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            // With multi-pass rendering, URP sets this for each eye but leaves the last one set for the desktop cameras that render after
            context.ExecuteCommandBuffer(_resetEyeIndexCommandBuffer);

            if (!_renderer || _settings.mirror.renderInExternalCameras)
            {
                return;
            }

            CameraTracker current = _activeCameraManager.current;
            _renderer.forceRenderingOff = current != null && camera != current.camera;
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (_renderer)
            {
                _renderer.forceRenderingOff = false;
            }
        }

        private static CommandBuffer CreateResetEyeIndexCommandBuffer()
        {
            CommandBuffer commandBuffer = new() { name = "Reset Stereo Eye Index" };
            commandBuffer.SetGlobalVector(kStereoEyeIndexPropertyId, Vector4.zero);
            return commandBuffer;
        }

        private void ReleaseRenderTexture()
        {
            if (_renderTexture != null)
            {
                RenderTexture.ReleaseTemporary(_renderTexture);
                _renderTexture = null;
            }
        }

        private bool IsVisibleFrom(Camera camera)
        {
            if ((camera.cullingMask & (1 << gameObject.layer)) == 0)
            {
                return false;
            }

            GeometryUtility.CalculateFrustumPlanes(camera.cullingMatrix, _frustumPlanes);
            return GeometryUtility.TestPlanesAABB(_frustumPlanes, _renderer.bounds);
        }

        private RenderTexture RenderForCamera(Camera camera)
        {
            // other cameras (Camera2, smooth camera) show the reflection rendered for the active camera, so keep rendering
            // it while the active camera looks away if they're allowed to show it
            if (!_settings.mirror.renderInExternalCameras && !IsVisibleFrom(camera))
            {
                return null;
            }

            Vector3 planePosition = transform.position;
            Vector3 planeNormal = transform.up;
            Plane plane = new(planeNormal, planePosition);

            // In FPFC the view is the desktop one, from the camera itself. XR can still be running then, but its eye poses come
            // from the headset rather than the FPFC camera, and an eye offset would show as parallax on the desktop.
            // This has to include multi-pass rendering, which can be turned on in AssetBundleLoadingTools' settings.
            bool stereoEnabled = XRSystem.displayActive && !_fpfcSettings.Enabled;
            int eyeHeight = stereoEnabled && XRSettings.eyeTextureHeight > 0 ? XRSettings.eyeTextureHeight : camera.pixelHeight;

            if (_lastStereoEnabled != stereoEnabled || _lastEyeHeight != eyeHeight)
            {
                _logger.LogInformation($"Rendering the mirror for '{camera.name}' in {(stereoEnabled ? $"stereo ({XRSettings.stereoRenderingMode})" : "mono")} with a view height of {eyeHeight} px");
                _lastStereoEnabled = stereoEnabled;
                _lastEyeHeight = eyeHeight;
            }

            // eyes are placed from the camera's own transform (the center eye), so they always match where it is rendering from
            Transform cameraTransform = camera.transform;
            float halfSeparation = stereoEnabled ? camera.stereoSeparation * 0.5f : 0;
            Vector3 leftEyePosition = cameraTransform.TransformPoint(new Vector3(-halfSeparation / cameraTransform.lossyScale.x, 0, 0));
            Vector3 rightEyePosition = cameraTransform.TransformPoint(new Vector3(halfSeparation / cameraTransform.lossyScale.x, 0, 0));

            // the reflection only exists in front of the mirror
            if (plane.GetDistanceToPoint(leftEyePosition) <= kMinEyeDistance || plane.GetDistanceToPoint(rightEyePosition) <= kMinEyeDistance)
            {
                return null;
            }

            UpdateCorners();

            Quaternion viewRotation = GetViewRotation(planeNormal);
            Matrix4x4 reflectionMatrix = CalculateReflectionMatrix(Plane(planePosition, planeNormal));
            float nearClipPlane = Mathf.Max(camera.nearClipPlane, 0.01f);

            Matrix4x4 leftView = CalculateViewMatrix(leftEyePosition, viewRotation, reflectionMatrix);
            Matrix4x4 leftProjection = CalculateMirrorProjection(leftView, nearClipPlane, camera.farClipPlane, out float frustumWidth, out float frustumHeight);
            Matrix4x4 rightView = CalculateViewMatrix(rightEyePosition, viewRotation, reflectionMatrix);
            Matrix4x4 rightProjection = CalculateMirrorProjection(rightView, nearClipPlane, camera.farClipPlane, out _, out _);

            // match the eye's pixel density over the part of the view the mirror covers
            float scale = stereoEnabled ? renderScale : renderScale * desktopResolutionScale;
            float viewHeight = 2 * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float relativeHeight = Mathf.Min(frustumHeight / viewHeight, kMaxRelativeResolution);
            int maxWidth = stereoEnabled ? SystemInfo.maxTextureSize / 2 : SystemInfo.maxTextureSize;
            int renderHeight = Mathf.Clamp(Mathf.RoundToInt(eyeHeight * relativeHeight * scale), 0, SystemInfo.maxTextureSize);
            int renderWidth = Mathf.Clamp(Mathf.RoundToInt(renderHeight * frustumWidth / frustumHeight), 0, maxWidth);

            if (renderWidth <= 0 || renderHeight <= 0)
            {
                return null;
            }

            // URP takes the number of samples from the texture a camera renders to, if anti aliasing is also on in the game's settings
            RenderTexture renderTexture = RenderTexture.GetTemporary(stereoEnabled ? renderWidth * 2 : renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, stereoEnabled ? 1 : _antiAliasing);

            UpdateMirrorCamera(camera);

            if (stereoEnabled)
            {
                // Both eyes go side by side in one texture. Each eye is rendered on its own and copied into its half,
                // since a full-target clear in URP would wipe the other eye if we rendered into a viewport.
                RenderTexture eyeTexture = RenderTexture.GetTemporary(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, _antiAliasing);

                // Textures with a different number of samples can't be copied to each other, so it has to be resolved first
                RenderTexture resolvedTexture = _antiAliasing > 1 ? RenderTexture.GetTemporary(renderWidth, renderHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1) : eyeTexture;

                RenderMirror(eyeTexture, leftEyePosition, viewRotation, leftView, leftProjection, planePosition, planeNormal);
                CopyEye(eyeTexture, resolvedTexture, renderTexture, 0);

                RenderMirror(eyeTexture, rightEyePosition, viewRotation, rightView, rightProjection, planePosition, planeNormal);
                CopyEye(eyeTexture, resolvedTexture, renderTexture, renderWidth);

                if (resolvedTexture != eyeTexture)
                {
                    RenderTexture.ReleaseTemporary(resolvedTexture);
                }

                RenderTexture.ReleaseTemporary(eyeTexture);
            }
            else
            {
                RenderMirror(renderTexture, leftEyePosition, viewRotation, leftView, leftProjection, planePosition, planeNormal);
            }

            _mirrorCamera.targetTexture = null;

            _material.SetMatrix(kMatrixLeftPropertyId, leftProjection * leftView);
            _material.SetMatrix(kMatrixRightPropertyId, rightProjection * rightView);
            _material.SetFloat(kStereoPropertyId, stereoEnabled ? 1 : 0);

            return renderTexture;
        }

        private static void CopyEye(RenderTexture eyeTexture, RenderTexture resolvedTexture, RenderTexture target, int x)
        {
            if (resolvedTexture != eyeTexture)
            {
                eyeTexture.ResolveAntiAliasedSurface(resolvedTexture);
            }

            Graphics.CopyTexture(resolvedTexture, 0, 0, 0, 0, eyeTexture.width, eyeTexture.height, target, 0, 0, x, 0);
        }

        private void UpdateCorners()
        {
            Vector3 min = _localBounds.min;
            Vector3 max = _localBounds.max;
            float y = _localBounds.center.y;

            _corners[0] = transform.TransformPoint(new Vector3(min.x, y, min.z));
            _corners[1] = transform.TransformPoint(new Vector3(max.x, y, min.z));
            _corners[2] = transform.TransformPoint(new Vector3(max.x, y, max.z));
            _corners[3] = transform.TransformPoint(new Vector3(min.x, y, max.z));
        }

        private Quaternion GetViewRotation(Vector3 planeNormal)
        {
            // look straight into the mirror, keeping world up as up where possible
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, planeNormal);

            if (up.sqrMagnitude < 0.0001f)
            {
                up = transform.forward;
            }

            return Quaternion.LookRotation(-planeNormal, up);
        }

        private static Matrix4x4 CalculateViewMatrix(Vector3 eyePosition, Quaternion viewRotation, Matrix4x4 reflectionMatrix)
        {
            // Unity's camera space looks down -Z
            return Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eyePosition, viewRotation, Vector3.one).inverse * reflectionMatrix;
        }

        // off-axis projection whose near plane rectangle exactly covers the mirror as seen from the eye
        private Matrix4x4 CalculateMirrorProjection(Matrix4x4 view, float near, float far, out float width, out float height)
        {
            float left = float.MaxValue;
            float right = float.MinValue;
            float bottom = float.MaxValue;
            float top = float.MinValue;

            foreach (Vector3 corner in _corners)
            {
                // points on the mirror aren't moved by the reflection, and they're all in front of the eye (-Z)
                Vector3 viewPoint = view.MultiplyPoint3x4(corner);
                float depth = Mathf.Max(-viewPoint.z, kMinEyeDistance);
                float x = viewPoint.x / depth;
                float y = viewPoint.y / depth;

                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }

            width = right - left;
            height = top - bottom;

            return Matrix4x4.Frustum(left * near, right * near, bottom * near, top * near, near, far);
        }

        private void RenderMirror(RenderTexture target, Vector3 eyePosition, Quaternion viewRotation, Matrix4x4 view, Matrix4x4 projection, Vector3 planePosition, Vector3 planeNormal)
        {
            _mirrorCamera.targetTexture = target;
            _mirrorCamera.rect = new Rect(0f, 0f, 1f, 1f);
            _mirrorCamera.transform.SetPositionAndRotation(eyePosition, viewRotation);
            _mirrorCamera.worldToCameraMatrix = view;
            _mirrorCamera.projectionMatrix = projection;

            // clip everything between the eye and the mirror
            Vector4 clipPlane = CameraSpacePlane(view, planePosition, planeNormal);
            _mirrorCamera.projectionMatrix = _mirrorCamera.CalculateObliqueMatrix(clipPlane);

            bool invertCulling = GL.invertCulling;
            GL.invertCulling = !invertCulling;
            _mirrorCamera.Render();
            GL.invertCulling = invertCulling;
        }

        private void CreateMirrorCamera()
        {
            // Build a bare camera instead of cloning the main camera: cloning runs the game's MainCamera.Awake (LIV etc.)
            // and its components can't all be removed (e.g. TrackedPoseDriver is required by other components).
            GameObject cameraGameObject = new("MirrorCamera");
            cameraGameObject.SetActive(false);
            cameraGameObject.transform.SetParent(transform, false);

            _mirrorCamera = cameraGameObject.AddComponent<Camera>();
            _mirrorCamera.enabled = false;

            UniversalAdditionalCameraData cameraData = cameraGameObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = false;
            cameraData.requiresColorTexture = false;
            cameraData.requiresDepthTexture = false;
            cameraData.allowXRRendering = false;

            cameraGameObject.hideFlags = HideFlags.HideAndDontSave;
            cameraGameObject.SetActive(true);
        }

        private void UpdateMirrorCamera(Camera currentCamera)
        {
            _mirrorCamera.CopyFrom(currentCamera);
            _mirrorCamera.enabled = false;
            _mirrorCamera.allowMSAA = _antiAliasing > 1;
            _mirrorCamera.allowHDR = false;
            _mirrorCamera.depthTextureMode = DepthTextureMode.None;
            _mirrorCamera.clearFlags = CameraClearFlags.SolidColor;
            _mirrorCamera.backgroundColor = Color.black;
            _mirrorCamera.cullingMask = (_mirrorCamera.cullingMask | AvatarLayers.kAllLayersMask) & ~(1 << kUserInterfaceLayer) & ~(1 << kNonReflectedParticlesLayer);
        }

        private static Vector4 Plane(Vector3 pos, Vector3 normal)
        {
            return new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(pos, normal));
        }

        private static Vector4 CameraSpacePlane(Matrix4x4 worldToCameraMatrix, Vector3 pos, Vector3 normal)
        {
            Vector3 pos2 = worldToCameraMatrix.MultiplyPoint(pos);
            Vector3 normalized = worldToCameraMatrix.MultiplyVector(normal).normalized;

            return Plane(pos2, normalized);
        }

        private static Matrix4x4 CalculateReflectionMatrix(Vector4 plane)
        {
            Matrix4x4 identity = Matrix4x4.identity;

            identity.m00 = 1f - 2f * plane.x * plane.x;
            identity.m01 = -2f * plane.x * plane.y;
            identity.m02 = -2f * plane.x * plane.z;
            identity.m03 = -2f * plane.x * plane.w;

            identity.m10 = -2f * plane.y * plane.x;
            identity.m11 = 1f - 2f * plane.y * plane.y;
            identity.m12 = -2f * plane.y * plane.z;
            identity.m13 = -2f * plane.y * plane.w;

            identity.m20 = -2f * plane.z * plane.x;
            identity.m21 = -2f * plane.z * plane.y;
            identity.m22 = 1f - 2f * plane.z * plane.z;
            identity.m23 = -2f * plane.z * plane.w;

            identity.m30 = 0f;
            identity.m31 = 0f;
            identity.m32 = 0f;
            identity.m33 = 1f;

            return identity;
        }
    }
}
