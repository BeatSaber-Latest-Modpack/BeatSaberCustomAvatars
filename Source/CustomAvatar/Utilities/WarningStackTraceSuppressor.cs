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
using UnityEngine;

namespace CustomAvatar.Utilities
{
    /// <summary>
    /// Avatars often reference scripts that don't exist in Beat Saber (e.g. DynamicBone), and Unity logs a warning with a
    /// full stack trace for every one of them when the avatar is loaded or instantiated. The warnings themselves are useful,
    /// but the stack traces are always the same and only flood the log, so they're turned off within this scope.
    /// Only use this around synchronous code; anything else running in between would lose its stack traces too.
    /// </summary>
    internal readonly struct WarningStackTraceSuppressor : IDisposable
    {
        private readonly StackTraceLogType _previous;

        private WarningStackTraceSuppressor(StackTraceLogType previous)
        {
            _previous = previous;
        }

        public static WarningStackTraceSuppressor Begin()
        {
            StackTraceLogType previous = Application.GetStackTraceLogType(LogType.Warning);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            return new WarningStackTraceSuppressor(previous);
        }

        public void Dispose()
        {
            Application.SetStackTraceLogType(LogType.Warning, _previous);
        }
    }
}
