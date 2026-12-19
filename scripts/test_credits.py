import ctypes, ctypes.wintypes as wt, time, subprocess, os
from PIL import Image, ImageGrab
import numpy as np
ROOT=r"C:\Users\lenev\WorkBuddy\2026-12-18-23-27-11"
EXE=os.path.join(ROOT,"pet","恶魔轮盘赌桌宠.exe")
u=ctypes.windll.user32
try: u.SetProcessDPIAware()
except Exception: pass
class BIH(ctypes.Structure):
    _fields_=[("biSize",wt.DWORD),("biWidth",wt.LONG),("biHeight",wt.LONG),("biPlanes",wt.WORD),
              ("biBitCount",wt.WORD),("biCompression",wt.DWORD),("biSizeImage",wt.DWORD),
              ("biXPelsPerMeter",wt.LONG),("biYPelsPerMeter",wt.LONG),("biClrUsed",wt.DWORD),("biClrImportant",wt.DWORD)]
def grab(h):
    r=wt.RECT(); u.GetWindowRect(h,ctypes.byref(r)); w,ht=r.right-r.left,r.bottom-r.top
    hdc=u.GetWindowDC(h); mdc=ctypes.windll.gdi32.CreateCompatibleDC(hdc)
    bmp=ctypes.windll.gdi32.CreateCompatibleBitmap(hdc,w,ht); ctypes.windll.gdi32.SelectObject(mdc,bmp)
    u.PrintWindow(h,mdc,2)
    bi=BIH(); bi.biSize=40; bi.biWidth=w; bi.biHeight=-ht; bi.biPlanes=1; bi.biBitCount=32
    buf=ctypes.create_string_buffer(w*ht*4); ctypes.windll.gdi32.GetDIBits(mdc,bmp,0,ht,buf,ctypes.byref(bi),0)
    im=Image.frombuffer("RGBA",(w,ht),buf,"raw","BGRA",0,1).convert("RGB")
    ctypes.windll.gdi32.DeleteObject(bmp); ctypes.windll.gdi32.DeleteDC(mdc); u.ReleaseDC(h,hdc); return im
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
def red(im):
    a=np.asarray(im).astype(int); return int(((a[:,:,0]>a[:,:,1]+60)&(a[:,:,0]>a[:,:,2]+60)).sum())
def shot_screen(name):
    im=ImageGrab.grab(all_screens=True); im.save(os.path.join(ROOT,"pet",name)); return im
def rclick(x,y):
    u.SetCursorPos(x,y); time.sleep(0.12)
    u.mouse_event(0x0008,0,0,0,0); time.sleep(0.04); u.mouse_event(0x0010,0,0,0,0)
def lclick(x,y):
    u.SetCursorPos(x,y); time.sleep(0.10)
    u.mouse_event(0x0002,0,0,0,0); time.sleep(0.04); u.mouse_event(0x0004,0,0,0,0)
def menu_popup(hwnd):
    return [x for x in wins() if "WindowsForms10" in x[1] and x[0]!=hwnd
            and (x[3].right-x[3].left)<500 and (x[3].bottom-x[3].top)<500]
def dlg_window(title):
    return [x for x in wins() if "WindowsForms10" in x[1] and x[2]==title]

kill(); subprocess.Popen([EXE],cwd=os.path.dirname(EXE))
for _ in range(30):
    time.sleep(0.2); ws=[x for x in wins() if "WindowsForms10.Window.8.app" in x[1] and (x[3].right-x[3].left)>200]
    if ws: break
hwnd,_,_,r0=ws[0]; sc=(r0.right-r0.left)/300.0
cx,cy=r0.left+int(150*sc),r0.top+int(115*sc)
print("pet",hwnd,"scale",sc,"face",cx,cy)
time.sleep(1.5)

# 右键菜单 → 设置（带重试，第一次点击有时只激活窗口）
dl=None
for attempt in range(6):
    rclick(cx,cy)
    ms=[]
    for _ in range(20):
        time.sleep(0.08); ms=menu_popup(hwnd)
        if ms: break
    if not ms: time.sleep(0.5); continue
    mr=ms[0][3]
    shot_screen("_cr_menu.png")
    print("menu rect", mr.left, mr.top, mr.right-mr.left, mr.bottom-mr.top)
    lclick(mr.left+60, mr.top+262)   # 菜单多了「检查更新」，设置下移到 262
    for _ in range(16):
        time.sleep(0.15); dl=dlg_window("设置")
        if dl: break
    if dl: break
    time.sleep(0.4)
print("settings dialog:",[(x[0],(x[3].left,x[3].top,x[3].right-x[3].left,x[3].bottom-x[3].top)) for x in dl])
im=shot_screen("_cr_settings.png")
assert dl, "settings dialog not found"
r=dl[0][3]; im.crop((r.left,r.top,r.right,r.bottom)).save(os.path.join(ROOT,"pet","_cr_settings_crop.png"))
lclick(r.left+135, r.top+350)   # 第一次激活设置窗口
time.sleep(0.35)
lclick(r.left+135, r.top+350)   # 第二次按下「制作人员 / 鸣谢」
time.sleep(1.4)
cf=dlg_window("设置 · 制作人员 / 鸣谢")
print("credits form:",[(x[0],(x[3].left,x[3].top,x[3].right-x[3].left,x[3].bottom-x[3].top)) for x in cf])
im2=shot_screen("_cr_credits.png")
assert cf, "credits form not found"
cr=cf[0][3]; im2.crop((cr.left,cr.top,cr.right,cr.bottom)).save(os.path.join(ROOT,"pet","_cr_credits_crop.png"))

# 点 QQ 号 10 下 → 制作人员彩蛋（红底画面）
print("done")
