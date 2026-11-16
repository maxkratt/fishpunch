using System.Runtime.CompilerServices;

// The Steam core implements the transport's internal interface and registers itself with it.
[assembly: InternalsVisibleTo("FishPunch.Steam")]
// The inspector reads whether the Steam core is installed and what Steam reports.
[assembly: InternalsVisibleTo("FishPunch.Editor")]
// The edit mode tests read the transport's internals.
[assembly: InternalsVisibleTo("FishPunch.Tests.Editor")]
