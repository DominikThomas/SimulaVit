"""Write a disposable Editor experiment patch outside Assets. Never applies it."""
from pathlib import Path
import difflib, subprocess, sys
root,dest=map(lambda p:Path(p).resolve(),sys.argv[1:])
assert not dest.is_relative_to(root/'Assets')
sha='1eec5bdb7c883bf59a8e831cb0d92be1af524695'
def git(*args):
    return subprocess.check_output(['git','-C',root,*args],text=True).strip()
assert git('rev-parse','HEAD')==sha and not git('status','--porcelain','--','Assets')
here=Path(__file__).parent
diff=[]
def modify(name,fn):
    path,=(root/'Assets').rglob(name+'.cs')
    rel=path.relative_to(root).as_posix()
    s=path.read_text(encoding='utf-8')
    diff.extend(difflib.unified_diff(s.splitlines(True),fn(s).splitlines(True),'a/'+rel,'b/'+rel))
def once(s,anchor,insert):
    assert s.count(anchor)==1, anchor
    return s.replace(anchor,insert+anchor)
def planet(s):
    # Signed delta updates only the paired render data. Keep production incision method intact.
    start=s.index('    internal void ApplyGeodesicValleySurface')
    stop=s.index('    internal void WriteGeodesicCarvingTerrainKey',start)
    method=s[start:stop].replace('ApplyGeodesicValleySurface','H2Raise').replace('heights[i] >= originalRadius','heights[i] <= originalRadius')
    return s[:start]+'#if UNITY_EDITOR\n'+method+'#endif\n'+s[start:]
def campaign(s):
    return once(s,'            stages = world.Startup.GenerateCoastalCampaignPlanet(config)', '''
            if (System.Environment.GetEnvironmentVariable("SIMULAVIT_H2") != null)
            {
                if (!job.globalTerrain || (job.variant != "T0" && job.variant != "T_RENDER_DOWN") ||
                    config.infillExcludedInlandBasins || config.geodesicSubdivisionLevel != 6 ||
                    config.hydrologyTerrainMode != HydrologyTerrainMode.Visible)
                    throw new InvalidOperationException("H2 requires a no-infill T0/T_RENDER_DOWN pair.");
                world.Planet.BypassGeodesicCarvingCache = true;
            }
''')
def rivers(s):
    anchor='            Clear(); planet = owner; topology = owner.GeodesicTopology; sourceTerrainMesh = surfaceMesh;'
    i=s.index(anchor,s.index('            LogCarvingHydrology($"pass-'))
    s=s[:i]+'''#if UNITY_EDITOR
            if (pass == passes && owner.CoastalAuditSettings.enabled && !Application.isPlaying &&
                System.Environment.GetEnvironmentVariable("SIMULAVIT_H2") != null)
                H2Prepare(owner, geometry, surfaceMesh, frozenOcean);
#endif
'''+s[i:]
    s=once(s,'        presentationTimes.AuditCompleteTicks =', '''#if UNITY_EDITOR
        if (h2Stem != null && !Application.isPlaying && planet.CoastalAuditSettings.enabled) H2Capture();
#endif
''')
    experiment=(here/'Study2.cs').read_text()
    guard=experiment[experiment.index('    static Trial Guard'):experiment.index('    public static void Run')]
    # Geographic locks come from the local A inspection, never reuse the extract's floor IDs.
    guard=guard.replace('if(w.seed==42&&w.level==7&&Foot(b).Any(k=>k==90742||k==22753))',
                        'if(Foot(b).Any(w.locked.Contains))')
    adjacent=(here.parent/'H1/Study.cs').read_text().split('    static IEnumerable<int> Adjacent')[1].rstrip()[:-1]
    helper=(here/'Preview.cs.in').read_text().replace('/*GUARD*/',guard+'    static IEnumerable<int> Adjacent'+adjacent)
    return s.replace('using System;', 'using System;\nusing System.IO;',1)+'\n'+helper
modify('PlanetGenerator',planet)
modify('GeodesicRiverSystem',rivers)
modify('CoastalAuditCampaign',campaign)
with dest.open('x',encoding='utf-8',newline='\n') as f:f.writelines(diff)
git('apply','--check','--whitespace=error',str(dest))
