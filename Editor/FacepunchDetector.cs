using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace FishNet.Transporting.FishPunch.Editing
{
    /// <summary>
    /// Finds Facepunch.Steamworks in the project and keeps the FISHPUNCH_FACEPUNCH define in step with it, so FishPunch.Steam compiles only when it can.
    /// </summary>
    /// <remarks>
    /// Any copy counts: the sample this package ships, the Asset Store's, or another package's. The define is set for the Standalone and
    /// Dedicated Server targets, the only ones Facepunch supports.
    /// </remarks>
    [InitializeOnLoad]
    internal static class FacepunchDetector
    {
        /// <summary>
        /// The define FishPunch.Steam's assembly definition requires.
        /// </summary>
        internal const string Define = "FISHPUNCH_FACEPUNCH";
        /// <summary>
        /// The start of every Facepunch.Steamworks assembly's name: Facepunch.Steamworks.Win64, .Win32 or .Posix.
        /// </summary>
        internal const string FacepunchAssemblyPrefix = "Facepunch.Steamworks";
        /// <summary>
        /// Steamworks.NET's assembly, which declares the same Steamworks namespace and cannot share a project with Facepunch.
        /// </summary>
        internal const string SteamworksNetAssemblyName = "com.rlabrecque.steamworks.net";
        /// <summary>
        /// A method added to Facepunch.Steamworks in the release FishPunch is built on; an older copy lacks it.
        /// </summary>
        private const string RequiredMethodTypeName = "Steamworks.SteamNetworkingSockets";
        private const string RequiredMethodName = "CreateRelaySocketFakeIP";

        private static readonly NamedBuildTarget[] DefineTargets = { NamedBuildTarget.Standalone, NamedBuildTarget.Server };

        /// <summary>
        /// What the last check found.
        /// </summary>
        internal static FacepunchInstall Current { get; private set; }

        static FacepunchDetector()
        {
            Current = Detect();

            // Changing defines inside a domain reload's static constructor is refused, so the define waits for the editor's next tick.
            EditorApplication.delayCall += SyncDefine;
        }

        /// <summary>
        /// Checks again and updates the define, for after an import or a delete.
        /// </summary>
        [MenuItem("Tools/FishPunch/Refresh Facepunch.Steamworks Detection", priority = 101)]
        internal static void Refresh()
        {
            Current = Detect();
            SyncDefine();
        }

        /// <summary>
        /// Looks through the loaded assemblies for Facepunch.Steamworks and Steamworks.NET.
        /// </summary>
        internal static FacepunchInstall Detect()
        {
            Assembly facepunchAssembly = null;
            bool hasSteamworksNet = false;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;

                if (IsFacepunchAssemblyName(name) && !assembly.IsDynamic && File.Exists(assembly.Location))
                    facepunchAssembly ??= assembly;
                else if (string.Equals(name, SteamworksNetAssemblyName, StringComparison.OrdinalIgnoreCase))
                    hasSteamworksNet = true;
            }

            if (facepunchAssembly is null)
                return new FacepunchInstall(false, null, null, false, hasSteamworksNet);

            Type socketsType = facepunchAssembly.GetType(RequiredMethodTypeName, throwOnError: false);
            bool isOutdated = socketsType is null || socketsType.GetMethods(BindingFlags.Public | BindingFlags.Static).All(method => method.Name != RequiredMethodName);

            return new FacepunchInstall(true, ToProjectPath(facepunchAssembly.Location), ReadVersion(facepunchAssembly), isOutdated, hasSteamworksNet);
        }

        /// <summary>
        /// Reads a Facepunch assembly's release, such as 2.5.2, from its file version: Facepunch leaves the assembly version at 1.0.0.0.
        /// </summary>
        /// <returns>The release, or null when the assembly does not carry one.</returns>
        private static string ReadVersion(Assembly assembly)
        {
            string fileVersion = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;

            return string.IsNullOrWhiteSpace(fileVersion) ? null : fileVersion.Trim();
        }

        /// <summary>
        /// True for the name of a Facepunch.Steamworks assembly, on any platform.
        /// </summary>
        internal static bool IsFacepunchAssemblyName(string assemblyName) => assemblyName is not null && assemblyName.StartsWith(FacepunchAssemblyPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Returns <paramref name="defines"/> with <paramref name="define"/> added or removed, or the same array when nothing changes.
        /// </summary>
        internal static string[] WithDefine(string[] defines, string define, bool isPresent)
        {
            bool hasDefine = defines.Contains(define);

            if (hasDefine == isPresent)
                return defines;

            if (isPresent)
                return defines.Append(define).ToArray();

            return defines.Where(existing => existing != define).ToArray();
        }

        /// <summary>
        /// Adds or removes the define on each target, touching only the targets that change, since each change recompiles.
        /// </summary>
        private static void SyncDefine()
        {
            bool isPresent = Current.IsInstalled && !Current.HasSteamworksNet;

            foreach (NamedBuildTarget target in DefineTargets)
            {
                PlayerSettings.GetScriptingDefineSymbols(target, out string[] defines);
                string[] updated = WithDefine(defines, Define, isPresent);

                if (ReferenceEquals(updated, defines))
                    continue;

                PlayerSettings.SetScriptingDefineSymbols(target, updated);
                Debug.Log(isPresent
                    ? $"FishPunch found Facepunch.Steamworks at {Current.Location} and added {Define} to the {target.TargetName} target."
                    : $"FishPunch removed {Define} from the {target.TargetName} target, since Facepunch.Steamworks is not usable in this project.");
            }
        }

        /// <summary>
        /// Shortens an absolute path inside the project to one starting at Assets or Packages.
        /// </summary>
        private static string ToProjectPath(string path)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);

            if (projectRoot is null || !path.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
                return path;

            return path.Substring(projectRoot.Length).TrimStart('/', '\\').Replace('\\', '/');
        }
    }

    /// <summary>
    /// Checks again whenever a Facepunch assembly is imported, moved or deleted. After a delete, a compile that fails would not reload the
    /// domain, so <see cref="FacepunchDetector"/>'s own check would never run and the define would be left behind.
    /// </summary>
    internal sealed class FacepunchAssemblyWatcher : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            IEnumerable<string> touched = importedAssets.Concat(deletedAssets).Concat(movedAssets);

            if (touched.Any(path => FacepunchDetector.IsFacepunchAssemblyName(Path.GetFileName(path))))
                FacepunchDetector.Refresh();
        }
    }

    /// <summary>
    /// What <see cref="FacepunchDetector"/> found.
    /// </summary>
    internal readonly struct FacepunchInstall
    {
        /// <summary>
        /// True when a Facepunch.Steamworks assembly is loaded.
        /// </summary>
        public readonly bool IsInstalled;
        /// <summary>
        /// Where it was loaded from, relative to the project when inside it.
        /// </summary>
        public readonly string Location;
        /// <summary>
        /// Its release, such as 2.5.2, or null when it is not installed or carries none.
        /// </summary>
        public readonly string Version;
        /// <summary>
        /// True when it predates the release FishPunch is built on (2.5.2).
        /// </summary>
        public readonly bool IsOutdated;
        /// <summary>
        /// True when Steamworks.NET is also in the project; the two cannot compile together.
        /// </summary>
        public readonly bool HasSteamworksNet;

        public FacepunchInstall(bool isInstalled, string location, string version, bool isOutdated, bool hasSteamworksNet)
        {
            IsInstalled = isInstalled;
            Location = location;
            Version = version;
            IsOutdated = isOutdated;
            HasSteamworksNet = hasSteamworksNet;
        }
    }
}
