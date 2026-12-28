"""Run <plugin>/build/Check.exe on the game's own Mono, in a separate process, without
starting the game: python tools/mono.py EditAccelerator [--game DIR] [check arguments]"""
import argparse, ctypes as c, os, sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
cli = argparse.ArgumentParser()
cli.add_argument('plugin')
local = root / 'game.path'
cli.add_argument('--game', default=os.environ.get('COM3D2_ROOT') or (local.is_file() and local.read_text('utf-8-sig').strip()))
opts, extra = cli.parse_known_args()
if not opts.game:
    sys.exit('Where is COM3D2? Use --game, set COM3D2_ROOT, or write the folder into game.path.')
game = Path(opts.game).resolve()
data = game / 'COM3D2x64_Data'
managed, mono = data / 'Managed', data / 'Mono'
exe = root / opts.plugin / 'build' / 'Check.exe'
if not exe.is_file():
    sys.exit(f'Missing {exe}. Run build.ps1 {opts.plugin} -Test first.')
os.chdir(exe.parent)
os.add_dll_directory(str(mono))
lib = c.CDLL(str(mono / 'mono.dll'))
ptr, text = c.c_void_p, c.c_char_p

def call(name, result, types, *args):
    fn = getattr(lib, 'mono_' + name)
    fn.restype = result
    fn.argtypes = types
    return fn(*(str(x).encode() if isinstance(x, (Path, str)) else x for x in args))

call('set_dirs', None, [text, text], managed, mono / 'etc')
paths = [managed, game / 'BepinEx' / 'core', game / 'BepinEx' / 'plugins', exe.parent]
call('set_assemblies_path', None, [text], os.pathsep.join(map(str, paths)))
domain = call('jit_init_version', ptr, [text, text], 'PluginCheck', 'v2.0.50727')
assert domain
assembly = call('domain_assembly_open', ptr, [ptr, text], domain, exe)
assert assembly
args = [str(exe), str(game), *extra]
argv = (text * (len(args) + 1))(*(a.encode() for a in args))
code = call('jit_exec', c.c_int, [ptr, ptr, c.c_int, ptr], domain, assembly, len(args), argv)
call('jit_cleanup', None, [ptr], domain)
sys.exit(code)
