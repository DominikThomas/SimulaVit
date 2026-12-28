#if SIMULAVIT_ECOLOGY_PLAYER
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

internal sealed class GeodesicEcologyPlayer : MonoBehaviour
{
    private string directory, requestPath;
    private FileStream lease;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void StartHeadless()
    {
        try
        {
            if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                || Application.productName != "SimulaVit Ecology")
                throw new InvalidOperationException("Use the dedicated ecology build with -batchmode -nographics.");
            string[] args = Environment.GetCommandLineArgs();
            string output = Path.GetFullPath(Argument(args, "-ecology-output"));
            string request = Path.GetFullPath(Argument(args, "-ecology-request"));
            if (Path.GetDirectoryName(request) != output || !File.Exists(request))
                throw new InvalidOperationException("The private run request must be in the output directory.");
            var lockFile = new FileStream(Path.Combine(output, "player.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            EcologyPlayerStorage.IsolatedPath = Path.Combine(output, "data");
            Directory.CreateDirectory(EcologyPlayerStorage.IsolatedPath);
            Application.runInBackground = true;
            Application.targetFrameRate = -1;
            var instance = new GameObject("Ecology Player").AddComponent<GeodesicEcologyPlayer>();
            instance.directory = output;
            instance.requestPath = request;
            instance.lease = lockFile;
            DontDestroyOnLoad(instance.gameObject);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Application.Quit(1);
        }
    }

    private static string Argument(string[] args, string name)
    {
        int position = Array.IndexOf(args, name);
        if (position < 0 || position + 1 == args.Length || !Path.IsPathFullyQualified(args[position + 1]))
            throw new ArgumentException("Missing absolute path for " + name);
        return args[position + 1];
    }

    private IEnumerator Start()
    {
        // Wait for PlanetScene lifecycle initialization.
        yield return null;
        yield return null;
        var stack = new Stack<IEnumerator>();
        try
        {
            var request = new GeodesicEcologyRunner.EcologyRequest();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(requestPath), request);
            stack.Push(new GeodesicEcologyRunner(SceneManager.GetActiveScene()).Run(request, directory, false));
        }
        catch (Exception exception)
        {
            Finish(exception);
            yield break;
        }

        while (stack.Count > 0)
        {
            object current;
            try
            {
                var iterator = stack.Peek();
                if (!iterator.MoveNext())
                {
                    (stack.Pop() as IDisposable)?.Dispose();
                    continue;
                }
                current = iterator.Current;
            }
            catch (Exception exception)
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                Finish(exception);
                yield break;
            }
            if (current is IEnumerator nested) stack.Push(nested);
            else yield return current;
        }
        Finish(null);
    }

    private void Finish(Exception error)
    {
        if (error != null)
        {
            File.WriteAllText(Path.Combine(directory, "player-error.txt"), error.ToString());
            Debug.LogException(error);
        }
        lease?.Dispose();
        Application.Quit(error == null ? 0 : error is OperationCanceledException ? 3 : 1);
    }
}
#endif
