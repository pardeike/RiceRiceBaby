"""Check frozen-payload preservation and delivery refusal paths without a game install."""
import importlib.util
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile
import xml.etree.ElementTree as ET


REPO = Path(__file__).resolve().parent.parent
SPEC = importlib.util.spec_from_file_location('stage_mod', REPO / 'scripts/stage-mod.py')
stage_mod = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(stage_mod)


class DeliveryContracts(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(dir=REPO / 'artifacts')
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.artifacts = self.root / 'artifacts'
        self.stage = self.artifacts / 'package/RiceRiceBaby'
        self.mods = self.root / 'verification-input'
        self.assembly = self.root / '1.7/Assemblies/RiceRiceBaby.dll'
        self.assembly.parent.mkdir(parents=True)
        self.assembly.write_bytes(b'current 1.7 build')
        (self.assembly.parent / 'CrossPromotion.dll').write_bytes(b'CrossPromotion 1.1.2 fixture')
        (self.root / '1.7/Defs').mkdir()
        shutil.copyfile(REPO / '1.7/Defs/Sounds.xml', self.root / '1.7/Defs/Sounds.xml')
        for name in ('Textures', 'Sounds'):
            shutil.copytree(REPO / '1.7' / name, self.root / '1.7' / name)
        for name in [*stage_mod.MUTABLE, 'Directory.Build.props']:
            target = self.root / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(REPO / name, target)
        for name, value in [('ROOT', self.root), ('ARTIFACTS', self.artifacts), ('STAGE', self.stage)]:
            handle = patch.object(stage_mod, name, value)
            handle.start()
            self.addCleanup(handle.stop)

    def prepare(self):
        stage_mod.stage(self.assembly)
        companion = self.artifacts / 'BridgeTools/RiceRiceBaby/RiceRiceBaby.BridgeTools.dll'
        companion.parent.mkdir(parents=True)
        companion.write_bytes(b'matching companion fixture')

    def test_public_package_preserves_published_files_and_ignores_repository_legacy(self):
        legacy = self.root / '1.6/Assemblies/RiceRiceBaby.dll'
        legacy.parent.mkdir(parents=True)
        legacy.write_bytes(b'unpublished repository DLL must remain untouched')
        self.prepare()
        baseline = stage_mod.baseline_files()
        with zipfile.ZipFile(self.artifacts / 'RiceRiceBaby.zip') as archive:
            for path, data in baseline.items():
                if path.as_posix() not in stage_mod.MUTABLE:
                    self.assertEqual(archive.read(path.as_posix()), data, str(path))
            self.assertEqual(archive.read('1.7/Assemblies/RiceRiceBaby.dll'), self.assembly.read_bytes())
            self.assertEqual(archive.read('1.7/Assemblies/CrossPromotion.dll'), b'CrossPromotion 1.1.2 fixture')
            self.assertEqual(archive.read('1.7/Textures/Whip/01.png'), baseline[Path('Textures/Whip/01.png')])
            self.assertFalse(any('BridgeTools' in n or 'RimBridgeServer.' in n for n in archive.namelist()))
            old_load = ET.fromstring(baseline[Path('LoadFolders.xml')])
            new_load = ET.fromstring(archive.read('LoadFolders.xml'))
            for version in old_load:
                self.assertEqual([p.text for p in new_load.find(version.tag)], [p.text for p in version])
            self.assertEqual([p.text for p in new_load.find('v1.7')], ['1.7'])
        self.assertEqual(legacy.read_bytes(), b'unpublished repository DLL must remain untouched')
        stage_mod.verify_deploy_input(self.mods, 'true')

    def test_corrupt_baseline_refuses_before_replacing_stage(self):
        self.prepare()
        before = stage_mod.files(self.stage)
        corrupt = self.root / 'corrupt.zip'
        corrupt.write_bytes(b'not the published archive')
        with patch.object(stage_mod, 'BASELINE', corrupt):
            with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
                stage_mod.stage(self.assembly)
        self.assertEqual(stage_mod.files(self.stage), before)

    def test_changed_frozen_stage_refuses_delivery(self):
        self.prepare()
        (self.stage / '1.6/Assemblies/RiceRiceBaby.dll').write_bytes(b'changed')
        with self.assertRaisesRegex(ValueError, 'staged frozen payload'):
            stage_mod.verify_deploy_input(self.mods, 'true')

    def test_stale_zip_and_newer_dll_refuse_delivery(self):
        self.prepare()
        self.assembly.write_bytes(b'newer build')
        with self.assertRaisesRegex(ValueError, 'staged mod DLL'):
            stage_mod.verify_deploy_input(self.mods, 'true')
        self.assembly.write_bytes(b'current 1.7 build')
        with zipfile.ZipFile(self.artifacts / 'RiceRiceBaby.zip', 'a') as archive:
            archive.writestr('unexpected.txt', 'stale package')
        with self.assertRaisesRegex(ValueError, 'public ZIP'):
            stage_mod.verify_deploy_input(self.mods, 'true')

    def test_existing_unpublished_files_refuse_delivery_without_changes(self):
        self.prepare()
        shutil.copytree(self.stage, self.mods / 'RiceRiceBaby')
        stage_mod.verify_deploy_input(self.mods, 'true')
        legacy = self.mods / 'RiceRiceBaby/1.6/Assemblies/RiceRiceBaby.dll'
        legacy.write_bytes(b'existing unpublished DLL')
        before = stage_mod.files(self.mods)
        with self.assertRaisesRegex(ValueError, 'Existing older installed files'):
            stage_mod.verify_deploy_input(self.mods, 'true')
        self.assertEqual(stage_mod.files(self.mods), before)

    def test_current_companion_is_required_only_for_paired_delivery(self):
        self.prepare()
        (self.artifacts / 'BridgeTools/RiceRiceBaby/RiceRiceBaby.BridgeTools.dll').unlink()
        with self.assertRaisesRegex(ValueError, 'companion build is missing'):
            stage_mod.verify_deploy_input(self.mods, 'true')
        stage_mod.verify_deploy_input(self.mods, 'false')

    def test_development_assemblies_cannot_enter_current_public_content(self):
        companion = self.root / '1.7/BridgeTools/RiceRiceBaby.BridgeTools.dll'
        companion.parent.mkdir()
        companion.write_bytes(b'development only')
        with self.assertRaisesRegex(ValueError, 'Development assembly'):
            stage_mod.stage(self.assembly)

    def test_output_verification_detects_stale_companion_and_extra_files(self):
        self.prepare()
        shutil.copytree(self.stage, self.mods / 'RiceRiceBaby')
        bundle = self.mods.parent / 'BridgeTools/RiceRiceBaby'
        shutil.copytree(self.artifacts / 'BridgeTools/RiceRiceBaby', bundle)
        shutil.copyfile(self.artifacts / 'RiceRiceBaby.zip', self.mods / 'RiceRiceBaby.zip')
        stage_mod.verify_install(self.mods, 'true')
        (bundle / 'RimBridgeServer.Sdk.dll').write_bytes(b'must not ship')
        with self.assertRaisesRegex(ValueError, 'installed companion'):
            stage_mod.verify_install(self.mods, 'true')
        (bundle / 'RimBridgeServer.Sdk.dll').unlink()
        (bundle / 'RiceRiceBaby.BridgeTools.dll').write_bytes(b'stale companion')
        with self.assertRaisesRegex(ValueError, 'installed companion'):
            stage_mod.verify_install(self.mods, 'true')
        (self.mods / 'RiceRiceBaby/unexpected.txt').write_text('extra')
        with self.assertRaisesRegex(ValueError, 'installed mod'):
            stage_mod.verify_install(self.mods, 'false')

    def test_normal_install_preserves_frozen_file_inodes_and_mtimes(self):
        self.prepare()
        shutil.copytree(self.stage, self.mods / 'RiceRiceBaby')
        installed = self.mods / 'RiceRiceBaby'
        frozen = [p for p in stage_mod.baseline_files() if p.as_posix() not in stage_mod.MUTABLE]
        for path in frozen:
            os.utime(installed / path, ns=(1000000000000000000, 1000000000000000000))
        def identities():
            return {p: ((s := (installed / p).stat()).st_dev, s.st_ino, s.st_mtime_ns) for p in frozen}
        before = identities()
        with (installed / '1.6/Assemblies/RiceRiceBaby.dll').open('rb'):
            stage_mod.install_unlocked(self.mods, 'true')
            self.assertEqual(identities(), before)
            stage_mod.install_unlocked(self.mods, 'true')
            self.assertEqual(identities(), before)
        stage_mod.verify_install(self.mods, 'true')

    def test_build_target_synchronizes_source_metadata(self):
        source = self.root / 'Source'
        source.mkdir()
        shutil.copyfile(REPO / 'Source/RiceRiceBaby.csproj', source / 'RiceRiceBaby.csproj')
        for name, element in [('About/About.xml', 'modVersion'), ('About/Manifest.xml', 'version')]:
            document = ET.parse(self.root / name)
            document.find(element).text = '0.0.0.0'
            document.write(self.root / name, encoding='utf-8', xml_declaration=True)
        env = dict(os.environ)
        env.pop('RIMWORLD_MOD_DIR', None)
        result = subprocess.run(['dotnet', 'msbuild', str(source / 'RiceRiceBaby.csproj'), '-t:SyncModMetadata', '-nologo'],
                                env=env, capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        expected = ET.parse(self.root / 'Directory.Build.props').findtext('.//ModVersion')
        self.assertEqual(ET.parse(self.root / 'About/About.xml').findtext('modVersion'), expected)
        self.assertEqual(ET.parse(self.root / 'About/Manifest.xml').findtext('version'), expected)

    def test_game_guard_recognizes_native_and_legacy_processes(self):
        tools = self.root / 'fake-tools'
        tools.mkdir()
        ps = tools / 'ps'
        ps.write_text('#!/bin/sh\nprintf "%s\\n" "$FIXTURE_PROCESS"\n')
        ps.chmod(0o755)
        for name in ['RimWorld', 'RimWorld by Ludeon Studios', 'RimWorldLinux64', 'RimWorldWin64.exe']:
            env = dict(os.environ, PATH=str(tools) + os.pathsep + os.environ['PATH'], FIXTURE_PROCESS='42 /game/' + name)
            result = subprocess.run([str(REPO / 'scripts/rimworld-deploy-guard.sh'), 'check-stopped'], env=env, capture_output=True, text=True)
            self.assertEqual(result.returncode, 2, result.stderr)
            self.assertIn('still running', result.stderr)


if __name__ == '__main__':
    unittest.main()
