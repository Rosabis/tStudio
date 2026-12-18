"""Exercise the bundled Blender queue without Blender or a real FBX importer."""
import ast
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from zipfile import ZipFile


def test_bridge():
    with ZipFile(Path(__file__).parent / 'AssetStudio.GUI/Resources/assetstudio_bridge.zip') as archive:
        assert archive.testzip() is None
        tree = ast.parse(archive.read('__init__.py'))
    tree.body = [node for node in tree.body if isinstance(node, ast.FunctionDef)
                 and node.name in {'package_path', 'atomic_json', 'process_job'}]
    context = SimpleNamespace(selected_objects=[], view_layer=SimpleNamespace(objects=SimpleNamespace(active=None)))
    env = dict(json=json, os=os, Path=Path, INSTANCE='test', PROTOCOL=1,
               bpy=SimpleNamespace(context=context), import_package=lambda path: path.name)
    exec(compile(tree, 'bridge', 'exec'), env)
    with TemporaryDirectory() as temp:
        folder = Path(temp)
        job = folder / 'job'
        job.mkdir()
        (job / 'Model.fbx').touch()
        (folder / 'outside.fbx').touch()
        ready = job / 'request.ready.json'
        request = dict(version=1, receiver='other', models=['Model.fbx', '../outside.fbx'])
        ready.write_text(json.dumps(request))
        assert env['process_job'](job) is None and ready.exists()
        request['receiver'] = 'test'
        ready.write_text(json.dumps(request))
        env['process_job'](job)
        result = json.loads((job / 'result.json').read_text())
        assert result['imported'] == ['Model.fbx'] and len(result['failed']) == 1
        assert not ready.exists()


if __name__ == '__main__':
    test_bridge()
