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

using System.ComponentModel;
using CustomAvatar.Avatar;
using CustomAvatar.Configuration;
using CustomAvatar.Logging;
using CustomAvatar.Utilities;
using JetBrains.Annotations;
using SiraUtil.Tools.FPFC;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SpatialTracking;
using Zenject;

namespace CustomAvatar.Rendering.Cameras
{
    internal abstract class CameraTracker : MonoBehaviour
    {
        private ILogger<CameraTracker> _logger;
        private Settings _settings;
        private ActiveCameraManager _activeCameraManager;
        private TrackedPoseDriver _trackedPoseDriver;
        private Pose _flippedOrigin = Pose.identity;
        private Pose _unflippedPose;
        private bool _isFlipped;

        internal Camera camera { get; private set; }

        internal Transform playerSpace { get; private protected set; }

        internal Transform origin { get; private protected set; }

        protected IFPFCSettings fpfcSettings { get; private set; }

        protected BeatSaberUtilities beatSaberUtilities { get; private set; }

        internal void UpdateCameraMask()
        {
            if (_logger == null || _settings == null || fpfcSettings == null)
            {
                return;
            }

            _logger.LogTrace($"Setting avatar culling mask and near clip plane on '{camera.name}'");

            camera.cullingMask = GetCameraMask(camera.cullingMask);
            camera.nearClipPlane = _settings.cameraNearClipPlane;
        }

        protected virtual int GetCameraMask(int mask)
        {
            mask |= AvatarLayers.kAlwaysVisibleMask | AvatarLayers.kMirrorMask;

            // FPFC basically ends up being a 3rd person camera
            if (fpfcSettings.Enabled || !beatSaberUtilities.hasFocus && _settings.hmdCameraBehaviour == HmdCameraBehaviour.AllCameras)
            {
                mask |= AvatarLayers.kOnlyInThirdPersonMask;
            }
            else
            {
                mask &= ~AvatarLayers.kOnlyInThirdPersonMask;
            }

            return mask;
        }

        protected virtual void Awake()
        {
            camera = GetComponent<Camera>();
            _trackedPoseDriver = GetComponent<TrackedPoseDriver>();
        }

        protected virtual void OnEnable()
        {
            if (_settings != null)
            {
                _settings.cameraNearClipPlane.changed -= OnCameraNearClipPlaneChanged;
                _settings.cameraNearClipPlane.changed += OnCameraNearClipPlaneChanged;
            }

            if (fpfcSettings != null)
            {
                fpfcSettings.PropertyChanged -= OnFpfcSettingsPropertyChanged;
                fpfcSettings.PropertyChanged += OnFpfcSettingsPropertyChanged;
            }

            if (beatSaberUtilities != null)
            {
                beatSaberUtilities.focusChanged -= OnFocusChanged;
                beatSaberUtilities.focusChanged += OnFocusChanged;

                // the camera can be enabled while the focus is already lost (e.g. a song starting)
                if (!beatSaberUtilities.hasFocus)
                {
                    UpdateFlippedOrigin();
                }

                RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
                RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
                RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
                RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            }

            _activeCameraManager?.Add(this);

            UpdateCameraMask();
        }

        /// <summary>
        /// Called right before this camera is culled and rendered.
        /// </summary>
        protected virtual void OnBeginRendering()
        {
            if (_settings.hmdCameraBehaviour != HmdCameraBehaviour.HmdOnly || beatSaberUtilities.hasFocus)
            {
                return;
            }

            // Only move the camera while it's rendering so everything that follows it (e.g. smooth camera) stays where it is.
            // URP reads the eyes' poses again after this event so moving the transform is enough for the HMD.
            transform.GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
            _unflippedPose = new Pose(position, rotation);
            _isFlipped = true;

            Pose flippedPose = _unflippedPose.GetTransformedBy(_flippedOrigin);
            transform.SetLocalPositionAndRotation(flippedPose.position, flippedPose.rotation);
            camera.cullingMask |= AvatarLayers.kOnlyInThirdPersonMask;
        }

        /// <summary>
        /// Called right after this camera was rendered.
        /// </summary>
        protected virtual void OnEndRendering()
        {
            if (!_isFlipped)
            {
                return;
            }

            _isFlipped = false;
            transform.SetLocalPositionAndRotation(_unflippedPose.position, _unflippedPose.rotation);
            UpdateCameraMask();
        }

        protected virtual void Start()
        {
            // prevent errors if this is instantiated via Object.Instantiate
            if (_logger == null)
            {
                Destroy(this);
                return;
            }

            OnEnable();
        }

        protected virtual void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;

            if (_settings != null)
            {
                _settings.cameraNearClipPlane.changed -= OnCameraNearClipPlaneChanged;
            }

            if (fpfcSettings != null)
            {
                fpfcSettings.PropertyChanged -= OnFpfcSettingsPropertyChanged;
            }

            if (beatSaberUtilities != null)
            {
                beatSaberUtilities.focusChanged -= OnFocusChanged;
            }

            _activeCameraManager?.Remove(this);
        }

        [Inject]
        [UsedImplicitly]
        private void Construct(
            ILogger<CameraTracker> logger,
            Settings settings,
            ActiveCameraManager activeCameraManager,
            IFPFCSettings fpfcSettings,
            BeatSaberUtilities beatSaberUtilities)
        {
            _logger = logger;
            _settings = settings;
            _activeCameraManager = activeCameraManager;
            this.fpfcSettings = fpfcSettings;
            this.beatSaberUtilities = beatSaberUtilities;
        }

        private void OnFocusChanged(bool hasFocus)
        {
            UpdateFlippedOrigin();
            UpdateCameraMask();
        }

        private void UpdateFlippedOrigin()
        {
            if (beatSaberUtilities.hasFocus)
            {
                _flippedOrigin = Pose.identity;
            }
            else if (_flippedOrigin == Pose.identity) // losing both input and VR focus raises two events, and the camera may be flipped already by the second
            {
                Quaternion rotation = Quaternion.Euler(0, 180, 0);

                _flippedOrigin = new Pose(
                    Vector3.ProjectOnPlane(rotation * -transform.localPosition * 2, Vector3.up) + Vector3.ProjectOnPlane(transform.localRotation * Vector3.forward, Vector3.up).normalized,
                    rotation);
            }

            if (_trackedPoseDriver != null)
            {
                _trackedPoseDriver.originPose = _flippedOrigin;
                _trackedPoseDriver.UseRelativeTransform = _settings.hmdCameraBehaviour == HmdCameraBehaviour.AllCameras;
            }
        }

        // OnPreCull and OnPostRender aren't called by scriptable render pipelines
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
        {
            if (renderingCamera == camera)
            {
                OnBeginRendering();
            }
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
        {
            if (renderingCamera == camera)
            {
                OnEndRendering();
            }
        }

        private void OnCameraNearClipPlaneChanged(float value)
        {
            UpdateCameraMask();
        }

        private void OnFpfcSettingsPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            UpdateCameraMask();
        }

        public override string ToString()
        {
            return $"{{ {nameof(camera)} = {UnityUtilities.GetTransformPath(camera)}, {nameof(playerSpace)} = {UnityUtilities.GetTransformPath(playerSpace)}, {nameof(origin)} = {UnityUtilities.GetTransformPath(origin)} }}";
        }
    }
}
