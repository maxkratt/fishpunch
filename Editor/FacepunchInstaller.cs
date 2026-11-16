using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace FishNet.Transporting.FishPunch.Editing
{
    /// <summary>
    /// Imports the Facepunch.Steamworks sample this package ships, for a project that has no copy of its own.
    /// </summary>
    internal static class FacepunchInstaller
    {
        /// <summary>
        /// The sample's display name, as package.json lists it.
        /// </summary>
        internal const string SampleDisplayName = "Facepunch.Steamworks 2.5.2";
        private const string PackageName = "com.maxkratt.fishpunch";

        /// <summary>
        /// Imports the sample, unless a copy of Facepunch.Steamworks is already loaded.
        /// </summary>
        [MenuItem("Tools/FishPunch/Import Facepunch.Steamworks", priority = 100)]
        internal static void Import()
        {
            FacepunchInstall install = FacepunchDetector.Detect();

            // A second copy would fail the compile with duplicate assemblies, so an existing one is always kept.
            if (install.IsInstalled)
            {
                EditorUtility.DisplayDialog("FishPunch", $"Facepunch.Steamworks is already in this project, at:\n\n{install.Location}\n\nFishPunch uses that copy.", "OK");

                return;
            }

            if (!TryFindSample(out Sample sample))
            {
                Debug.LogError($"FishPunch could not find its \"{SampleDisplayName}\" sample. Import it from the Package Manager: select FishPunch, open Samples, and press Import beside it.");

                return;
            }

            if (sample.Import(Sample.ImportOptions.OverridePreviousImports))
                Debug.Log($"FishPunch imported Facepunch.Steamworks to {sample.importPath}. Scripts recompile twice: once for the new assemblies, once for the {FacepunchDetector.Define} define.");
            else
                Debug.LogError($"FishPunch could not import the \"{SampleDisplayName}\" sample. Import it from the Package Manager's Samples tab instead.");
        }

        /// <summary>
        /// Finds the sample in the installed version of this package.
        /// </summary>
        private static bool TryFindSample(out Sample sample)
        {
            PackageInfo packageInfo = PackageInfo.FindForAssembly(typeof(FacepunchInstaller).Assembly);
            string packageName = packageInfo?.name ?? PackageName;
            string packageVersion = packageInfo?.version;

            sample = Sample.FindByPackage(packageName, packageVersion).FirstOrDefault(candidate => candidate.displayName == SampleDisplayName);

            return !string.IsNullOrEmpty(sample.displayName);
        }
    }
}
