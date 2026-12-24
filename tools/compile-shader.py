"""Compiles Glass.hlsl with the compiler that ships with Windows."""
import ctypes as c, pathlib, sys

root = pathlib.Path(__file__).resolve().parent.parent / "src" / "GameHub.App"
src = (root / "Glass.hlsl").read_bytes()
dll = c.WinDLL("d3dcompiler_47")
code, errors = c.c_void_p(), c.c_void_p()
hr = dll.D3DCompile(src, c.c_size_t(len(src)), b"Glass.hlsl", None, None, b"main", b"ps_3_0", 1 << 15, 0, c.byref(code), c.byref(errors))

def read(blob):
    table = c.cast(c.cast(blob, c.POINTER(c.c_void_p))[0], c.POINTER(c.c_void_p))
    pointer = c.WINFUNCTYPE(c.c_void_p, c.c_void_p)(table[3])(blob)
    size = c.WINFUNCTYPE(c.c_size_t, c.c_void_p)(table[4])(blob)
    return c.string_at(pointer, size)

if errors.value: print(read(errors).decode())
if hr: sys.exit(1)
(root / "Glass.ps").write_bytes(read(code))
print("Glass.ps", len(read(code)), "bytes")
