"""Run <plugin>/build/Check.exe on the game's own Mono, in a separate process, without
starting the game: python tools/mono.py EditAccelerator [--game DIR] [check arguments]"""
import argparse, ctypes as c, os, sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
cli = argparse.ArgumentParser()
cli.add_argument('plugin')
local = root / 'game.path'
cli.add_argument('--game', default=os.environ.get('COM3D2_ROOT') or (local.is_file() and local.read_text('utf-8-sig').strip()))
cli.add_argument('--build', help='folder with Check.exe, if not <plugin>/build')
opts, extra = cli.parse_known_args()
if not opts.game:
    sys.exit('Where is COM3D2? Use --game, set COM3D2_ROOT, or write the folder into game.path.')
game = Path(opts.game).resolve()
data = game / 'COM3D2x64_Data'
managed, mono = data / 'Managed', data / 'Mono'
# COM3D2.5 (Unity 2022) has another Mono
bleeding = game / 'MonoBleedingEdge'
new = bleeding.is_dir()
if new:
    mono = bleeding
home = next((d for d in (root / opts.plugin, root / 'Patches' / opts.plugin) if d.is_dir()), root / opts.plugin)
exe = Path(opts.build or home / 'build').resolve() / 'Check.exe'
if not exe.is_file():
    sys.exit(f'Missing {exe}. Run build.ps1 {opts.plugin} -Test first.')
os.chdir(exe.parent)
engine = mono / 'EmbedRuntime' / 'mono-2.0-bdwgc.dll' if new else mono / 'mono.dll'
os.add_dll_directory(str(engine.parent))
lib = c.CDLL(str(engine))
ptr, text = c.c_void_p, c.c_char_p

def call(name, result, types, *args):
    fn = getattr(lib, 'mono_' + name)
    fn.restype = result
    fn.argtypes = types
    return fn(*(str(x).encode() if isinstance(x, (Path, str)) else x for x in args))

call('set_dirs', None, [text, text], managed, mono / 'etc')
paths = [managed, game / 'BepinEx' / 'core', game / 'BepinEx' / 'plugins', exe.parent]
call('set_assemblies_path', None, [text], os.pathsep.join(map(str, paths)))
domain = call('jit_init_version', ptr, [text, text], 'PluginCheck', 'v4.0.30319' if new else 'v2.0.50727')
assert domain
assembly = call('domain_assembly_open', ptr, [ptr, text], domain, exe)
assert assembly
args = [str(exe), str(game), *extra]
argv = (text * (len(args) + 1))(*(a.encode() for a in args))
code = call('jit_exec', c.c_int, [ptr, ptr, c.c_int, ptr], domain, assembly, len(args), argv)
call('jit_cleanup', None, [ptr], domain)
sys.exit(code)
