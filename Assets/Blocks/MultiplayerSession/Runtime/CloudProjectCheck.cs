using UnityEngine;

namespace Blocks.Sessions
{
    /// <summary>
    /// Warns in Play Mode when the project is not linked to a Unity Cloud project.
    /// Without a link, Multiplayer Services cannot start, so sessions cannot be created or joined.
    /// </summary>
    internal static class CloudProjectCheck
    {
        #region Fields & Properties

        private const string k_NotLinkedMessage =
            "Sessions cannot start because this project is not linked to a Unity Cloud project. " +
            "Open Edit > Project Settings > Services, link or create a project, then enter Play Mode again.";

        private static bool s_Warned;

        /// <summary>
        /// True when the project has a Unity Cloud project id.
        /// </summary>
        public static bool IsLinked => !string.IsNullOrEmpty(Application.cloudProjectId);

        #endregion

        #region Public Methods

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWarning() => s_Warned = false;

        /// <summary>
        /// Logs a warning with the steps to link the project, once per Play session, if it is not linked yet.
        /// </summary>
        public static void WarnIfNotLinked()
        {
            if (s_Warned || !Application.isPlaying || IsLinked)
            {
                return;
            }

            s_Warned = true;
            Debug.LogWarning(k_NotLinkedMessage);
        }

        /// <summary>
        /// Call when a session button is pressed. Returns true, after repeating the warning,
        /// when the project is not linked, so the caller can stop without logging an error.
        /// </summary>
        public static bool BlockIfNotLinked()
        {
            if (IsLinked)
            {
                return false;
            }

            Debug.LogWarning(k_NotLinkedMessage);
            return true;
        }

        #endregion
    }
}
