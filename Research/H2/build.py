"""Generate disposable H2 assembly. Fail if source revision or extraction anchors change."""
from pathlib import Path
import shutil, subprocess, sys
root, build, dll = (Path(s).resolve() for s in sys.argv[1:])
here = Path(__file__).resolve().parent
sha = "1eec5bdb7c883bf59a8e831cb0d92be1af524695"
def git(*args):
    return subprocess.check_output(['git', '-C', root, *args], text=True).strip()
assert git('rev-parse','HEAD') == sha and not git('status','--porcelain','--','Assets')
if not (build/'h2-generated').exists():
    build.mkdir()
    (build/'h2-generated').touch()
subprocess.run([sys.executable, here.parent/'H1/prepare.py', root, build, dll], check=True)
def get(name):
    (f,) = (root/'Assets').rglob(name+'.cs')
    return f.read_text(encoding='utf-8-sig')
def section(s,a,b):
    start=s.index(a)
    return s[start:s.index(b,start)]
for name in """GeodesicRiverShoreline GeodesicMaskedOceanGeometry GeodesicTinLakeSediment
GeodesicTinLakeCrossings GeodesicRiverOutletAudit GeodesicSedimentCorridorRuntime
GeodesicRiverOutletRuntime""".split():
    (build/(name+'.cs')).write_text(get(name))
compat=build/'Compat.cs'
compat.write_text(compat.read_text().replace('enum IndexFormat {}','enum IndexFormat {UInt32}')
                  .replace('public static class','public static partial class').replace('public struct Vector3','public partial struct Vector3').replace('record struct Color','partial record struct Color'))
study=build/'Study.cs'
s=study.read_text()
study.write_text(s[:s.index('    public static void Run')].replace('static class Study','static partial class Study') +
                 s[s.index('    static IEnumerable<int> Adjacent'):])
r=get('GeodesicRiverSystem')
# Keep R's actual geometry loops. Exclude presentation cache, diagnostic clocks, debug markers and mouth list.
body=section(r,'        var rendered = new bool[TinDrainage','        presentationTimes.Paths = networkWatch')
body=body[:body.index('            int finalCentre')]+'        }\n'
body+=section(r,'        var corridorInletLakes','        var corridorWatch')
body+='        DrawSedimentCorridors(rendered, renderedLakeOutlets, vertices, indices, colors);\n'
body=body.replace('var crossings =','crossings =').replace('RecordMeanderDiagnosticSpan','null')
skip=('presentationTimes.', 'PresentationTimings.', 'var crossingWatch','crossingWatch.', 'var lakePathWatch',
      'long lakeRibbonBefore','long ribbonStarted','long gradeStarted','RecordRiverColour','LogSediment','Debug.Log',
      'paths[','if (rejectedUphill','ObserveAcceptedRadialVariation','presentationReaches.')
body='\n'.join(l for l in body.splitlines() if not l.strip().startswith(skip))
(build/'Loops.cs').write_text('''using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
public sealed partial class GeodesicRiverSystem {
''' + section(r,'    public double ResolvedDrainageAreaThreshold','    private double lakeMilliseconds') +
    section(r,'    private void AddRawTinLine','    private int RetainedOceanCellAtCoast').rsplit('        if (ReferenceEquals(colors, presentationBuildColours))',1)[0].replace('if (ReferenceEquals(colors, presentationBuildColours)) presentationTimes.RibbonTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;', '')
    + '''    }
    void Draw(List<Vector3> vertices, List<int> indices, List<Color> colors) {
        var delivery=DrainageDelivery;
        double threshold=ResolvedDrainageAreaThreshold;
''' + body + '\n    }\n}\n')
for path in here.glob('*.cs'):
    shutil.copy(path,build)
