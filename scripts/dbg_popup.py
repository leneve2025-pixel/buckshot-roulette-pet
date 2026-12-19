import ctypes, ctypes.wintypes as wt, time, subprocess, os
u=ctypes.windll.user32
try: u.SetProcessDPIAware()
except Exception: pass
subprocess.run(["powershell","-NoProfile","-Command","Get-Process | Where-Object { $_.ProcessName -like '*轮盘*' } | Stop-Process -Force -ErrorAction SilentlyContinue"],capture_output=True)
time.sleep(1.2)
subprocess.Popen([r"C:\Users\lenev\WorkBuddy\2026-12-18-23-27-11\pet\恶魔轮盘赌桌宠.exe"], cwd=r"C:\Users\lenev\WorkBuddy\2026-12-18-23-27-11\pet")
time.sleep(2.0)
def dump(tag):
    P=ctypes.WINFUNCTYPE(ctypes.c_bool,wt.HWND,wt.LPARAM); out=[]
    def cb(h,lp):
        if u.IsWindowVisible(h):
            b=ctypes.create_unicode_buffer(128); u.GetClassNameW(h,b,128)
            t=ctypes.create_unicode_buffer(256); u.GetWindowTextW(h,t,256)
            r=wt.RECT(); u.GetWindowRect(h,ctypes.byref(r))
            out.append((h,b.value,t.value,(r.left,r.top,r.right-r.left,r.bottom-r.top)))
        return True
    u.EnumWindows(P(cb),0)
    print("==",tag)
    for x in out:
        if "WindowsForms10" in x[1] or "#32768" in x[1] or (150<x[3][2]<600 and 100<x[3][3]<600): print("  ",x)
dump("before")
u.SetCursorPos(2275,995); time.sleep(0.2)
u.mouse_event(0x0008,0,0,0,0); time.sleep(0.05); u.mouse_event(0x0010,0,0,0,0)
time.sleep(0.8)
dump("after right-click")
