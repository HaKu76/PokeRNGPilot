"""Reserve the Azahar RPC endpoint while allowing unrelated player sessions."""
import ctypes as c
from ctypes import wintypes as w
from pathlib import Path
import subprocess
import threading
import struct


class Entry(c.Structure):
    _fields_ = [('size', w.DWORD), ('usage', w.DWORD), ('pid', w.DWORD),
                ('heap', c.c_size_t), ('module', w.DWORD), ('threads', w.DWORD),
                ('parent', w.DWORD), ('priority', w.LONG), ('flags', w.DWORD),
                ('name', w.WCHAR * 260)]


k = c.WinDLL('kernel32', use_last_error=True)
k.CreateToolhelp32Snapshot.restype = k.OpenProcess.restype = w.HANDLE
k.CloseHandle.argtypes = [w.HANDLE]
k.Process32FirstW.argtypes = k.Process32NextW.argtypes = [w.HANDLE, c.POINTER(Entry)]
k.QueryFullProcessImageNameW.argtypes = [w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD)]


def sessions():
    snap = k.CreateToolhelp32Snapshot(2, 0)
    if snap == c.c_void_p(-1).value:
        raise c.WinError(c.get_last_error())
    try:
        row = Entry(c.sizeof(Entry))
        result = {}
        more = k.Process32FirstW(snap, c.byref(row))
        while more:
            name = row.name.lower()
            if name == 'azahar.exe':
                result[row.pid] = name
            more = k.Process32NextW(snap, c.byref(row))
        if c.get_last_error() != 18:
            raise c.WinError(c.get_last_error())
        return result
    finally:
        k.CloseHandle(snap)


def rpc_owners(port=45987):
    # AF_INET / UDP_TABLE_OWNER_PID, matching CtrAutomationRpc.OwnsPort.
    size = w.DWORD(4096)
    for _ in range(4):
        buf = c.create_string_buffer(size.value)
        error = c.windll.iphlpapi.GetExtendedUdpTable(buf, c.byref(size), False, 2, 1, 0)
        if error == 122:
            continue
        if error:
            raise c.WinError(error)
        return [struct.unpack_from('<I', buf, p+8)[0]
                for p in range(4, 4+12*struct.unpack_from('<I', buf)[0], 12)
                if struct.unpack_from('>H', buf, p+4)[0] == port]
    raise RuntimeError('Unstable UDP table')


def require_lab(directory):
    active = sessions()
    if list(active.values()) != ['azahar.exe']:
        raise RuntimeError('No exclusive Azahar lab session')
    pid = next(iter(active))
    handle = k.OpenProcess(0x1000, False, pid)
    if not handle:
        raise c.WinError(c.get_last_error())
    try:
        path = c.create_unicode_buffer(32768)
        size = w.DWORD(len(path))
        if not k.QueryFullProcessImageNameW(handle, 0, path, c.byref(size)):
            raise c.WinError(c.get_last_error())
        if Path(path.value) != Path(directory).resolve() / 'azahar.exe':
            raise RuntimeError('Refusing to control a player instance')
    finally:
        k.CloseHandle(handle)
    return pid


def guard_rpc(client, lab):
    # Recheck on retries too. A stale client must not send to a new player.
    original = client.socket

    class LabSocket:
        def __getattr__(self, name):
            return getattr(original, name)

        def sendto(self, *args):
            if rpc_owners(client.port) != [require_lab(lab)]:
                raise RuntimeError('No exclusive Azahar RPC binding')
            return original.sendto(*args)

    client.socket = LabSocket()
    return client


def launch(lab, rom, env):
    lab = Path(lab).resolve()
    work = Path(__file__).resolve().parents[1] / 'work'
    if lab not in (work / 'ctr-scenes', work / 'tf-lab/Azahar') or sessions() or rpc_owners():
        raise RuntimeError('Azahar already running or RPC port occupied')
    proc = subprocess.Popen([lab / 'azahar.exe', rom], cwd=lab, env=env,
        creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS,
        startupinfo=subprocess.STARTUPINFO(dwFlags=1, wShowWindow=0))

    def yield_to_player():
        while proc.poll() is None:
            try:
                if sessions().keys() - {proc.pid} or set(rpc_owners()) - {proc.pid}:
                    break
            except OSError:
                break
            try:
                proc.wait(timeout=.25)
            except subprocess.TimeoutExpired:
                continue
        if proc.poll() is None:
            proc.terminate()

    threading.Thread(target=yield_to_player, daemon=True).start()
    return proc
