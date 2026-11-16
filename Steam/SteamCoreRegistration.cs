using UnityEngine;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Registers the Steam core with <see cref="FishPunchTransport"/> as this assembly loads.
    /// </summary>
    /// <remarks>
    /// The registration runs before the first scene loads in a build or on entering play mode, and after every domain reload in the editor,
    /// so the inspector can read Steam's status in edit mode too.
    /// </remarks>
    internal static class SteamCoreRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterAtRuntime() => Register();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterInEditor() => Register();
#endif

        private static void Register() => SteamCoreRegistry.Register(transport => new FacepunchSteamCore(transport), FacepunchSteamCore.ReadStatus);
    }
}
