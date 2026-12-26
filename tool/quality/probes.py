"""Positive and negative Roslyn controls. Fixtures are never imported by Unity."""
from pathlib import Path
import json
import subprocess

FIXTURES = {
    'Model/Domain/HospitalCampaign.cs': '''
namespace Expedition.Hospital {
    public class Journey { public int at; }
    public class HospitalCampaign { public Journey trip = new Journey(); }
}''',
    'Model/Domain/Bad.cs': '''
using UnityEngine;
namespace Expedition.Hospital {
    public class Rogue {
        void Preview(HospitalCampaign game, string name) {
            game.trip.at++;
            if (name == "药") System.IO.File.WriteAllText("foo","bar");
            Random.Range(0,1);
            Input.GetButton("A");
        }
        void Catch() { try { } catch { /* empty */ } }
    }
}''',
    'View/Bad.cs': '''
using Expedition.Hospital;
using UnityEditor;
class Bad : MonoBehaviour {
    void Update() { GameObject.Find("a"); }
    void Run(HospitalCampaign game) { game.trip.at = 1; }
}''',
    'View/Good.cs': '''
#if UNITY_EDITOR
using UnityEditor;
#endif
class Good {
    void Update() { int n = 1; }
    void Run() { try { } catch { throw; } }
}'''
}


def check(exe, owners, out, expected):
    fixture = out/'controls'
    for relative, data in FIXTURES.items():
        path = fixture/relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(data,encoding='utf8')
    raw = subprocess.check_output(['dotnet',exe,fixture,owners],timeout=120)
    (out/'controls.json').write_bytes(raw)
    findings = json.loads(raw)['findings']
    missed = expected - {f['id'] for f in findings}
    if missed or any(f['file']=='View/Good.cs' for f in findings):
        raise ValueError(f'Analyzer controls: missed={missed} findings={findings}')
