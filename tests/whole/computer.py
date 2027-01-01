"""What the whole test knows of this computer: how busy its cores are, how much memory is left, whether a game plays, and a container for each part,
so that whatever a part has started is measured with it and ends with it (contract ontology/contracts/whole-test.md, section 2)."""
import ctypes
import json
import os
import re
import subprocess
import time
from ctypes import wintypes as w

K = ctypes.WinDLL("kernel32", use_last_error=True)
NT = ctypes.WinDLL("ntdll")
GAME = re.compile(r"^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)$", re.I)   # as scripts/autopilot.ps1, Game-Process
GB = 2 ** 30


class _Memory(ctypes.Structure):
    _fields_ = [("length", w.DWORD), ("load", w.DWORD)] + [(n, ctypes.c_ulonglong) for n in ("ram", "ram_free", "page", "page_free", "virt", "virt_free", "ext")]


class _Process(ctypes.Structure):
    _fields_ = [("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD), ("heap", ctypes.c_size_t), ("module", w.DWORD), ("threads", w.DWORD), ("parent", w.DWORD),
                ("priority", ctypes.c_long), ("flags", w.DWORD), ("name", w.WCHAR * 260)]


class _Accounts(ctypes.Structure):
    _fields_ = [(n, ctypes.c_longlong) for n in ("user", "kernel", "period_user", "period_kernel")] + [(n, w.DWORD) for n in ("faults", "processes", "active", "ended")]


class _Limits(ctypes.Structure):
    _fields_ = [("process_time", ctypes.c_longlong), ("job_time", ctypes.c_longlong), ("flags", w.DWORD), ("least", ctypes.c_size_t), ("most", ctypes.c_size_t), ("active", w.DWORD),
                ("affinity", ctypes.c_size_t), ("priority", w.DWORD), ("scheduling", w.DWORD), ("io", ctypes.c_ulonglong * 6), ("process_memory", ctypes.c_size_t),
                ("job_memory", ctypes.c_size_t), ("peak_process", ctypes.c_size_t), ("peak_job", ctypes.c_size_t)]


class _Used(ctypes.Structure):
    _fields_ = [("now", ctypes.c_ulonglong), ("peak", ctypes.c_ulonglong)]


for name, result, args in (("CreateJobObjectW", w.HANDLE, (ctypes.c_void_p, w.LPCWSTR)), ("SetInformationJobObject", w.BOOL, (w.HANDLE, ctypes.c_int, ctypes.c_void_p, w.DWORD)),
                           ("QueryInformationJobObject", w.BOOL, (w.HANDLE, ctypes.c_int, ctypes.c_void_p, w.DWORD, ctypes.c_void_p)),
                           ("AssignProcessToJobObject", w.BOOL, (w.HANDLE, w.HANDLE)), ("TerminateJobObject", w.BOOL, (w.HANDLE, w.UINT)), ("CloseHandle", w.BOOL, (w.HANDLE,)),
                           ("CreateToolhelp32Snapshot", w.HANDLE, (w.DWORD, w.DWORD)), ("Process32FirstW", w.BOOL, (w.HANDLE, ctypes.c_void_p)),
                           ("Process32NextW", w.BOOL, (w.HANDLE, ctypes.c_void_p)), ("GlobalMemoryStatusEx", w.BOOL, (ctypes.c_void_p,)),
                           ("GetSystemTimes", w.BOOL, (ctypes.c_void_p,) * 3), ("OpenProcess", w.HANDLE, (w.DWORD, w.BOOL, w.DWORD)),
                           ("GetProcessTimes", w.BOOL, (w.HANDLE,) + (ctypes.c_void_p,) * 4), ("WaitForSingleObject", w.DWORD, (w.HANDLE, w.DWORD))):
    f = getattr(K, name); f.restype = result; f.argtypes = args
NT.NtResumeProcess.argtypes = (w.HANDLE,); NT.NtResumeProcess.restype = ctypes.c_long


class Container:
    """One part and everything it starts. Closing it, also by the end of the runner itself, ends them all."""
    ACCOUNTS, LIMITS, USED = 1, 9, 28
    ENDS_WITH_ME, NO_MORE_MEMORY, ONE_PRIORITY, LOW = 0x2000, 0x200, 0x20, 0x4000

    def __init__(self, command, folder, env, output, most_gb=None):
        self.job, self.process = K.CreateJobObjectW(None, None), None
        if not self.job: raise ctypes.WinError(ctypes.get_last_error())
        try: self._begin(command, folder, env, output, most_gb)
        except BaseException:
            # nothing half begun stays behind, least of all a process that stands still
            if self.process and self.process.poll() is None: self.process.kill()
            K.CloseHandle(self.job); self.job = None
            raise

    def _begin(self, command, folder, env, output, most_gb):
        limits = _Limits(); limits.flags = self.ENDS_WITH_ME | self.ONE_PRIORITY | (self.NO_MORE_MEMORY if most_gb else 0)
        limits.priority = self.LOW   # whatever a part starts, and whatever it asks for
        limits.job_memory = int((most_gb or 0) * GB)
        if not K.SetInformationJobObject(self.job, self.LIMITS, ctypes.byref(limits), ctypes.sizeof(limits)): raise ctypes.WinError(ctypes.get_last_error())
        suspended = 0x4   # it runs only once it is in the container, so that nothing it starts is outside
        self.process = subprocess.Popen(command, cwd=folder, env=env, stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT,
                                        creationflags=suspended | subprocess.BELOW_NORMAL_PRIORITY_CLASS | subprocess.CREATE_NO_WINDOW)
        handle = w.HANDLE(int(self.process._handle))
        if not K.AssignProcessToJobObject(self.job, handle): raise ctypes.WinError(ctypes.get_last_error())
        if NT.NtResumeProcess(handle) < 0: raise OSError("the part could not be woken")

    def _ask(self, what, into):
        return into if K.QueryInformationJobObject(self.job, what, ctypes.byref(into), ctypes.sizeof(into), None) else None

    def worked(self):
        """Seconds of work of all its processes so far, ended ones included."""
        a = self._ask(self.ACCOUNTS, _Accounts())
        return (a.user + a.kernel) / 1e7 if a else 0.0

    def memory(self):
        """GB it has taken: now, and at most so far."""
        u = self._ask(self.USED, _Used())
        if u: return u.now / GB, u.peak / GB
        limits = self._ask(self.LIMITS, _Limits())
        return (limits.peak_job / GB,) * 2 if limits else (0.0, 0.0)

    def ended(self): return self.process.poll()

    def close(self):
        """Ends whatever still runs of it."""
        if not self.job: return
        K.TerminateJobObject(self.job, 1)
        try: self.process.wait(30)
        except subprocess.TimeoutExpired: pass
        for _ in range(100):   # its children let go of their files a moment later
            a = self._ask(self.ACCOUNTS, _Accounts())
            if not a or a.active == 0: break
            time.sleep(0.05)
        K.CloseHandle(self.job); self.job = None


class Computer:
    """The computer's own numbers, or those of a file that stands for them (--room)."""
    def __init__(self, room=None):
        self.room, self.last, self.all_busy = room, None, 0.0
        self._game, self._asked = None, -1.0
        self._times()

    def _said(self):
        if self.room:
            for _ in range(20):   # it may just be written
                try:
                    with open(self.room, encoding="utf-8-sig") as f: return json.load(f)
                except (OSError, ValueError): time.sleep(0.02)
        return {}

    def _times(self):
        idle, kernel, user = (ctypes.c_ulonglong() for _ in range(3))
        K.GetSystemTimes(ctypes.byref(idle), ctypes.byref(kernel), ctypes.byref(user))
        now = idle.value, kernel.value + user.value   # the kernel's time holds the idle one
        if self.last and now[1] > self.last[1]: self.all_busy = 1 - (now[0] - self.last[0]) / (now[1] - self.last[1])
        self.last = now

    def look(self, parts_used):
        """parts_used: cores the running parts of this test kept busy since the last look. Gives cores; busy: those busy with other things; memory_gb, ram_gb: what is free, and whether that is
        without any part of this test, as the numbers of a file are."""
        said = self._said()
        self._times()
        cores = said.get("cores", os.cpu_count() or 1)
        m = _Memory(); m.length = ctypes.sizeof(m); K.GlobalMemoryStatusEx(ctypes.byref(m))
        return {"cores": cores, "busy": said["busy"] if "busy" in said else max(0.0, self.all_busy * (os.cpu_count() or 1) - parts_used),
                "memory_gb": (said["memory_gb"], True) if "memory_gb" in said else (m.page_free / GB, False),
                "ram_gb": (said["ram_gb"], True) if "ram_gb" in said else (m.ram_free / GB, False)}

    def plays(self):
        """Who plays at this moment: None, "run" (a test run) or "mine". Asked before each start, so an answer holds for a fifth of a second."""
        if self.room:
            said = self._said()
            if "game" in said: return said["game"]
        if time.monotonic() - self._asked > 0.2: self._game, self._asked = self.game(), time.monotonic()
        return self._game

    @staticmethod
    def _born(pid):
        """When a process began, in seconds as a file's time is; None when that can't be known."""
        h = K.OpenProcess(0x1000, False, pid)
        if not h: return None
        t = [ctypes.c_ulonglong() for _ in range(4)]
        ok = K.GetProcessTimes(h, *(ctypes.byref(x) for x in t))
        K.CloseHandle(h)
        return t[0].value / 1e7 - 11644473600 if ok else None

    @staticmethod
    def game():
        """A test run is only what surely is one: the one game there is, which says since it began that its autopilot plays. Everything else counts as mine, also when it can't be seen what runs."""
        ap = os.path.join(os.environ.get("LOCALAPPDATA", ""), "BannerlordAgents", "autopilot")
        snapshot = K.CreateToolhelp32Snapshot(0x2, 0)
        if snapshot in (None, 0, w.HANDLE(-1).value): return "mine"
        p = _Process(); p.size = ctypes.sizeof(p)
        games, more = set(), K.Process32FirstW(snapshot, ctypes.byref(p))
        seen = bool(more)
        while more:
            if GAME.match(p.name[:-4] if p.name.lower().endswith(".exe") else p.name): games.add(p.pid)
            more = K.Process32NextW(snapshot, ctypes.byref(p))
        whole = ctypes.get_last_error() == 18   # no more files: the list was read to its end
        K.CloseHandle(snapshot)
        if not seen or not whole: return "mine"
        # a run closes its game and starts it again; its switch stays there meanwhile
        if not games: return "run" if os.path.exists(os.path.join(ap, "on.json")) else None
        try:
            path = os.path.join(ap, "status.json")
            with open(path, encoding="utf-8-sig") as f: said = json.load(f)
            born = Computer._born(said.get("pid") or 0)
            return "run" if said.get("autopilot") is True and games == {said.get("pid")} and born is not None and os.path.getmtime(path) >= born else "mine"
        except (OSError, ValueError, AttributeError, TypeError, ctypes.ArgumentError): return "mine"


class Process:
    """Another process, to see whether it still runs."""
    def __init__(self, pid): self.handle = K.OpenProcess(0x100000, False, pid)

    def gone(self): return not self.handle or K.WaitForSingleObject(self.handle, 0) == 0
