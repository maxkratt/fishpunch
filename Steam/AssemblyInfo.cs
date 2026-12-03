using UnityEngine.Scripting;

/* No assembly references FishPunch.Steam: it registers itself from SteamCoreRegistration. Managed code stripping drops an unreferenced assembly whole, which loses that registration in IL2CPP builds, so the assembly is always linked. */
[assembly: AlwaysLinkAssembly]
