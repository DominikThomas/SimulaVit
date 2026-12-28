using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    [UnityTest, Timeout(86400000)]
    public IEnumerator HeadlessEcologyExperiment()
    {
        string mode = Environment.GetEnvironmentVariable("SIMULAVIT_ECOLOGY_MODE");
        if (string.IsNullOrEmpty(mode)) Assert.Ignore("Use the ecology experiment command in Docs/GEODESIC_ECOLOGY_EXPERIMENTS.md.");
        Assert.That(mode == "validate" || mode == "run", Is.True, "Unknown ecology mode.");
        string directory = Environment.GetEnvironmentVariable("SIMULAVIT_TEST_OUTPUT");
        Assert.That(directory, Is.Not.Null.And.Not.Empty, "Use the local test launcher.");
        var request = new GeodesicEcologyRunner.EcologyRequest();
        if (mode == "run")
            JsonUtility.FromJsonOverwrite(File.ReadAllText(Environment.GetEnvironmentVariable("SIMULAVIT_ECOLOGY_REQUEST")), request);
        yield return LoadScene();
        yield return new GeodesicEcologyRunner(scene).Run(request, Path.Combine(directory, "ecology"), mode == "validate");
    }
}
