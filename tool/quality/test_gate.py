import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from xml.etree import ElementTree as ET
from evidence import match, Missing, verify
from gate import delta, scope
import release


class GateTests(unittest.TestCase):
    def test_parameter_multiplicity(self):
        plan = ['R9(False)','R9(True)']
        match(plan, plan[::-1], 'ok')
        for actual in [['R9(False)']*2,['R9(False)','other']]:
            with self.assertRaises(ValueError):
                match(plan, actual, 'discovery')
        with self.assertRaises(Missing):
            match(plan, [], 'run')

    def test_scope_and_diagnostic_identity(self):
        task = dict(allow=['A'],protect=['Packages/'])
        with self.assertRaises(ValueError):
            scope({'A':'1'},{'B':'1'},task)
        task['allow'].append('Packages/a')
        with self.assertRaises(ValueError):
            scope({}, {'Packages/a':'1'}, task)
        f = dict(file='a',symbol='A',detail='catch{}',id='CS002')
        self.assertEqual([],list(delta([f],[dict(f,line=12)])))
        self.assertEqual(1,len(list(delta([f],[dict(f,symbol='B')]))))

    def test_xml_and_job(self):
        plan = ['R9(False)','R9(True)']
        job = dict(id='42',status='completed',duration=1,summary=dict(total=2,passed=2,failed=0,skipped=0,inconclusive=0),
                   results=[dict(fullName=n,status='Passed') for n in plan])
        with tempfile.TemporaryDirectory() as d:
            project = Path(d).resolve()
            path = project/'test.xml'
            def check():
                return verify(plan,plan,job,'42',path,project,'EditMode')
            with self.assertRaises(Missing):
                check()
            path.touch()
            with self.assertRaises(Missing):
                check()
            attrs = dict(result='Passed',total='2',passed='2',failed='0',skipped='0',inconclusive='0')
            root = ET.Element('test-run',attrs)
            suite = ET.SubElement(root,'test-suite',attrs,type='Assembly',fullname=str(project/'Library/ScriptAssemblies/a.dll'))
            ET.SubElement(suite,'property',name='platform',value='EditMode')
            for n in plan:
                ET.SubElement(suite,'test-case',result='Passed',fullname=n)
            tree = ET.ElementTree(root)
            tree.write(path)
            self.assertEqual(check()['executed'],2)
            for k,v in [('id','41'),('status','running')]:
                with patch.dict(job,{k:v}), self.assertRaises(ValueError):
                    check()
            suite.set('passed','1')
            tree.write(path)
            with self.assertRaises(ValueError):
                check()
            suite.set('passed','2')
            ET.SubElement(suite,'failure',site='TearDown')
            tree.write(path)
            with self.assertRaises(ValueError):
                check()

    def test_package_isolation(self):
        with tempfile.TemporaryDirectory() as d, patch.object(release,'BUILDS',Path(d).resolve()):
            root = release.BUILDS
            def fixture(name):
                folder = root/name
                for key in release.REQUIRED:
                    f = folder/key
                    f.parent.mkdir(exist_ok=True,parents=True)
                    f.write_bytes(b'fixture')
                return dict(folder=name,origin='existing' if name=='Hospital-3D' else 'L4',
                            sha256=release.digest(folder),source='x',run='q')
            active = fixture('Hospital-3D')
            backup = fixture('Candidate-backup')
            pointer = root/'index.json'
            pointer.write_text(json.dumps(dict(active=active,rollback=backup)))
            before = pointer.read_bytes()
            for name in ('Hospital-3D','Candidate-backup','Candidate-../Hospital-3D','..','Candidate-x/test'):
                with self.assertRaises((ValueError,FileExistsError)):
                    release.candidate(name,True)
            bad = fixture('Candidate-failure')
            (root/bad['folder']/'UnityPlayer.dll').write_bytes(b'changed')
            with self.assertRaises(ValueError):
                release.switch(bad,pointer)
            self.assertEqual(before,pointer.read_bytes())
            for entry in (active,backup):
                release.verified(entry)


if __name__ == '__main__':
    unittest.main()
