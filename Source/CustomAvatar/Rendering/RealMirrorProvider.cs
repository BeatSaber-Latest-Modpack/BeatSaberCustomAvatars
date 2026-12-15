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

using CustomAvatar.Configuration;
using CustomAvatar.Player;
using HMUI;
using UnityEngine;
using Zenject;

namespace CustomAvatar.Rendering
{
    internal class RealMirrorProvider : MonoBehaviour
    {
        private StereoMirrorRenderer _mirror;

        private IInstantiator _instantiator;
        private SettingsManager _settingsManager;
        private MirrorHelper _mirrorHelper;
        private HierarchyManager _hierarchyManager;
        private Settings _settings;

        [Inject]
        protected void Construct(IInstantiator instantiator, MirrorHelper mirrorHelper, Settings settings, SettingsManager settingsManager, HierarchyManager hierarchyManager)
        {
            _instantiator = instantiator;
            _mirrorHelper = mirrorHelper;
            _settings = settings;
            _settingsManager = settingsManager;
            _hierarchyManager = hierarchyManager;
        }

        protected void Awake()
        {
            Vector2 mirrorSize = new(4, 2);
            _mirror = _mirrorHelper.CreateMirror(new Vector3(0, mirrorSize.y / 2, _hierarchyManager.GetComponent<ScreenSystem>().topScreen.transform.position.z), Quaternion.Euler(-90f, 0, 0), mirrorSize, transform);

            if (_mirror == null)
            {
                return;
            }

            _instantiator.InstantiateComponent<AutoResizeMirror>(_mirror.gameObject);
        }

        protected void OnEnable()
        {
            _settings.mirror.renderScale.changed += OnMirrorRenderScaleChanged;
            _settings.mirror.antiAliasingLevel.changed += OnMirrorAntiAliasingLevelChanged;

            UpdateMirrorRenderSettings(_settings.mirror.renderScale, _settings.mirror.antiAliasingLevel);
        }

        protected void OnDisable()
        {
            _settings.mirror.renderScale.changed -= OnMirrorRenderScaleChanged;
            _settings.mirror.antiAliasingLevel.changed -= OnMirrorAntiAliasingLevelChanged;
        }

        private void UpdateMirrorRenderSettings(float scale, int antiAliasingLevel)
        {
            _mirror.renderScale = scale;
            _mirror.desktopResolutionScale = _settingsManager.settings.quality.vrResolutionScale;
            _mirror.antiAliasing = antiAliasingLevel;
        }

        private void OnMirrorRenderScaleChanged(float renderScale)
        {
            UpdateMirrorRenderSettings(renderScale, _settings.mirror.antiAliasingLevel);
        }

        private void OnMirrorAntiAliasingLevelChanged(int antiAliasingLevel)
        {
            UpdateMirrorRenderSettings(_settings.mirror.renderScale, antiAliasingLevel);
        }

        /// <summary>
        /// Keeps the mirror on the floor and as large as the menu's screens, which can be moved and scaled (e.g. by SmallMenu).
        /// </summary>
        private class AutoResizeMirror : MonoBehaviour
        {
            // in units of the top screen, which is 160 wide and 14 high; the back button on its left has to stay clickable
            private const float kWidth = 139.3f;
            private const float kTop = 5.2f;

            private PlayerAvatarManager _playerAvatarManager;
            private Transform _topScreen;

            [Inject]
            protected void Construct(PlayerAvatarManager playerAvatarManager, HierarchyManager hierarchyManager)
            {
                _playerAvatarManager = playerAvatarManager;
                _topScreen = hierarchyManager.GetComponent<ScreenSystem>().topScreen.transform;
            }

            protected void OnEnable()
            {
                // not injected yet the first time
                if (_topScreen)
                {
                    UpdateSize();
                }
            }

            protected void Start()
            {
                UpdateSize();
            }

            protected void LateUpdate()
            {
                UpdateSize();
            }

            private void UpdateSize()
            {
                Vector3 position = _topScreen.position;
                float scale = _topScreen.lossyScale.x;
                float bottom = _playerAvatarManager.GetFloorOffset();
                float height = Mathf.Max(0.01f, position.y + kTop * scale - bottom);

                // plane is 10 m in size at scale 1, width is x and height is z
                transform.position = new Vector3(position.x, bottom + height / 2, position.z);
                transform.localScale = new Vector3(kWidth * scale / 10, 1, height / 10);
            }
        }
    }
}
