"""Assemble a standalone, disposable .NET project from the audited Git checkout."""
from pathlib import Path
import sys, shutil
root, build, dll = (Path(s).resolve() for s in sys.argv[1:])
build.mkdir(exist_ok=True)
here=Path(__file__).resolve().parent
def source(name):
    files=list((root/'Assets').rglob(name+'.cs'))
    assert len(files)==1, files
    return files[0].read_text(encoding="utf-8-sig")
def write(name, text):
    (build/(name+'.cs')).write_text(text)
for name in """PlanetRuntimeDescriptor PlanetGridType SimpleNoise PlanetTerrainSampler PlanetTerrainSettings
GeodesicHydrologyTerrain GeodesicTinHydrology GeodesicTinBasins GeodesicTinBasinInspection
GeodesicSnapshotIO GeodesicInlandUplift GeodesicOceanConnectivity GeodesicHydrologyTopology
IGeodesicHydrologyTopology GeodesicGridTopology IcosphereRenderGeometry IcosphereRenderGeometryCache
IcosphereDirectionMapping IcosphereDirectionMappingBuilder PlanetSeedUtilityTests GeodesicHydrologyTerrainTests
GeodesicTinHydrologyTests GeodesicTinLakeRouting GeodesicTinLakeRouting.SpillDiagnostics GeodesicTinLakeGeometry
GeodesicTinSedimentCorridors GeodesicRiverWidthProfile
GeodesicOceanDrainagePlan GeodesicDrainageDelivery GeodesicTinLakeGeometryTests GeodesicTinLakeRoutingTests
GeodesicValleyCarving GeodesicRiverVisibleGradeAuditTests GeodesicRiverWidthProfileTests
GeodesicRiverVisibleGradeAudit GeodesicRiverUphillDebug GeodesicRiverTerrain
GeodesicGenerationFingerprint GeodesicDrainageDeliveryTests
GeodesicTinBasinTests GeodesicInlandUpliftTests""".split():
    write(name,source(name))
def omit(name,start,end):
    s=source(name)
    write(name,s[:s.index(start)]+s[s.index(end,s.index(start)):])
omit('IcosphereRenderMeshBuilder','    public static Mesh','    private static void BuildIcosahedron')
for name,marker in [('GeodesicVisibleHydrology','    public static Vector3[] InteriorPath'),
                    ('GeodesicHydrologyMapping','    public static void CompleteOceanBoundaryDiagnostics')]:
    write(name,source(name).split(marker)[0]+'}\n')
p=source('PlanetGenerator')
write('Sea','''using UnityEngine;
public static class PlanetGenerator {
    public const int GenerationVersion = 2;
'''+p[p.index('    private readonly struct GeodesicSeaLevelCandidate'):p.index('    void ResolveGeodesicSeaLevelRadius')]+'''
    public static float Sea(GeodesicGridTopology GeodesicTopology, float[] geodesicRawTerrainRadius) {
        float BasePlanetRadius=8f, targetPercent=70f, resolvedGeodesicSeaLevelRadius;
        int count=geodesicRawTerrainRadius.Length;
'''+p[p.index('        GeodesicSeaLevelCandidate[] candidates'):p.index('        resolvedGeodesicSeaLevelOffset =',p.index('        GeodesicSeaLevelCandidate[] candidates'))]+'''
        return resolvedGeodesicSeaLevelRadius;
    }
}''')
for path in here.glob('*.cs'):
    shutil.copy(path,build)
shutil.copy(dll,build/'nunit.framework.dll')
(build/'Audit.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
<NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>
<Reference Include="nunit.framework"><HintPath>nunit.framework.dll</HintPath></Reference>
</ItemGroup></Project>''')
name='GeodesicOceanConnectivityTests'
s=source(name)
write(name,s[:s.index('    [Test]\n    public void ExcludedBasin')]+s[s.index('    [Test]\n    public void DisabledOcean'):s.index('    [Test]\n    public void OceanTriangles')]+'}\n')
