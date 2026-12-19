import ctypes, ctypes.wintypes as wt, time, subprocess, os
from PIL import Image
ROOT=r"C:\Users\lenev\WorkBuddy\2026-12-18-23-27-11"
EXE=os.path.join(ROOT,"pet","恶魔轮盘赌桌宠.exe")
u=ctypes.windll.user32; g=ctypes.windll.gdi32
try: u.SetProcessDPIAware()
except Exception: pass
class BIH(ctypes.Structure):
    _fields_=[("biSize",wt.DWORD),("biWidth",wt.LONG),("biHeight",wt.LONG),("biPlanes",wt.WORD),
              ("biBitCount",wt.WORD),("biCompression",wt.DWORD),("biSizeImage",wt.DWORD),
              ("biXPelsPerMeter",wt.LONG),("biYPelsPerMeter",wt.LONG),("biClrUsed",wt.DWORD),("biClrImportant",wt.DWORD)]
def grab(h):
    r=wt.RECT(); u.GetWindowRect(h,ctypes.byref(r)); w,ht=r.right-r.left,r.bottom-r.top
    hdc=u.GetWindowDC(h); mdc=g.CreateCompatibleDC(hdc); bmp=g.CreateCompatibleBitmap(hdc,w,ht); g.SelectObject(mdc,bmp)
    u.PrintWindow(h,mdc,2)
    bi=BIH(); bi.biSize=40; bi.biWidth=w; bi.biHeight=-ht; bi.biPlanes=1; bi.biBitCount=32
    buf=ctypes.create_string_buffer(w*ht*4); g.GetDIBits(mdc,bmp,0,ht,buf,ctypes.byref(bi),0)
    im=Image.frombuffer("RGBA",(w,ht),buf,"raw","BGRA",0,1).convert("RGB")
    g.DeleteObject(bmp); g.DeleteDC(mdc); u.ReleaseDC(h,hdc); return im
def wins():
    P=ctypes.WINFUNCTYPE(ctypes.c_bool,wt.HWND,wt.LPARAM); out=[]
    def cb(h,lp):
        if u.IsWindowVisible(h):
            b=ctypes.create_unicode_buffer(128); u.GetClassNameW(h,b,128)
            t=ctypes.create_unicode_buffer(256); u.GetWindowTextW(h,t,256)
            r=wt.RECT(); u.GetWindowRect(h,ctypes.byref(r))
            out.append((h,b.value,t.value,r))
        return True
    u.EnumWindows(P(cb),0); return out
def kill():
    subprocess.run(["powershell","-NoProfile","-Command","Get-Process | Where-Object { $_.ProcessName -like '*轮盘*' } | Stop-Process -Force -ErrorAction SilentlyContinue"],capture_output=True)
    time.sleep(1.2)
kill(); subprocess.Popen([EXE],cwd=os.path.dirname(EXE))
for _ in range(30):
    time.sleep(0.2)
    ws=[x for x in wins() if "WindowsForms10.Window.8.app" in x[1] and (x[3].right-x[3].left)>200]
    if ws: break
hwnd,_,_,r0=ws[0]; sc=(r0.right-r0.left)/300.0
cx,cy=r0.left+int(150*sc),r0.top+int(115*sc)
u.SetCursorPos(cx,cy); time.sleep(0.15)
u.mouse_event(0x0008,0,0,0,0); time.sleep(0.04); u.mouse_event(0x0010,0,0,0,0)
time.sleep(0.5)
ms=[x for x in wins() if "WindowsForms10.Window.20808" in x[1]]
print("menu:",[(x[0],(x[3].left,x[3].top,x[3].right-x[3].left,x[3].bottom-x[3].top)) for x in ms])
if ms:
    grab(ms[0][0]).save(os.path.join(ROOT,"pet","_ex_menu.png")); print("menu shot saved")
# 键盘 Down x5 -> 设置 API...
for i in range(5):
    u.keybd_event(0x28,0,0,0); u.keybd_event(0x28,2,0,0); time.sleep(0.08)
u.keybd_event(0x0D,0,0,0); u.keybd_event(0x0D,2,0,0)
time.sleep(1.2)
print("windows now:")
for x in wins():
    if x[2] or ("WindowsForms10" in x[1]):
        r=x[3]; w,ht=r.right-r.left,r.bottom-r.top
        if 100<w<1200 and 100<ht<900:
            print("  ",x[0],x[1],repr(x[2]),(r.left,r.top,w,ht))
dl=[x for x in wins() if x[2]=="设置"]
if dl:
    grab(dl[0][0]).save(os.path.join(ROOT,"pet","_ex_settings.png")); print("settings shot saved")
