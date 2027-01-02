using UnityEngine;

internal static class EcologyPlayerStorage
{
#if SIMULAVIT_ECOLOGY_PLAYER || SIMULAVIT_SNAPSHOT_PLAYER
    internal static string IsolatedPath { get; set; }
    internal static bool IsIsolated => true;
    internal static string DataPath => IsolatedPath ??
        throw new System.InvalidOperationException("Ecology Player requires a private data path.");
#else
    internal static bool IsIsolated => false;
    internal static string DataPath => Application.persistentDataPath;
#endif
}
