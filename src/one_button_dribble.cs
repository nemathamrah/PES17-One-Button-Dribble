using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Pes17OneButtonDribble {
    internal sealed class KeyDef { public ushort Vk; public bool Extended; }
    internal sealed class Step { public string[] Names; public int Hold; public int Gap; }
    internal sealed class Macro {
        public int Vk; public string Label; public string[] BaseNames; public string When; public int VariantIndex;
        public List<Step> Steps = new List<Step>();
    }
    internal static class Native {
        [DllImport("user32.dll", SetLastError=true)] public static extern bool RegisterHotKey(IntPtr hWnd,int id,uint modifiers,uint vk);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool UnregisterHotKey(IntPtr hWnd,int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError=true)] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
        [DllImport("user32.dll", SetLastError=true)] public static extern uint SendInput(uint count,INPUT[] inputs,int size);
        [DllImport("user32.dll", SetLastError=true)] public static extern uint MapVirtualKey(uint code,uint mapType);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vKey);
        [DllImport("user32.dll", SetLastError=true)] public static extern int SetWindowLong(IntPtr hWnd,int nIndex,int dwNewLong);
        [DllImport("user32.dll", SetLastError=true)] public static extern int GetWindowLong(IntPtr hWnd,int nIndex);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint uPeriod);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint uPeriod);
        [DllImport("kernel32.dll", SetLastError=true)] public static extern IntPtr OpenProcess(uint dwDesiredAccess,bool bInheritHandle,uint dwProcessId);
        [DllImport("kernel32.dll", SetLastError=true)] public static extern bool ReadProcessMemory(IntPtr hProcess,IntPtr lpBaseAddress,byte[] lpBuffer,UIntPtr nSize,out UIntPtr lpNumberOfBytesRead);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr hObject);
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx,dy; public uint mouseData,dwFlags,time; public UIntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk,wScan; public uint dwFlags,time; public UIntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
    }
    internal sealed class ToastForm : Form {
        const int GWL_EXSTYLE=-20, WS_EX_NOACTIVATE=0x08000000, WS_EX_TOOLWINDOW=0x00000080, WS_EX_TRANSPARENT=0x00000020;
        readonly Label label; readonly System.Windows.Forms.Timer hideTimer;
        public ToastForm() {
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true; Opacity=0; Width=1; Height=1; StartPosition=FormStartPosition.Manual;
            BackColor=Color.FromArgb(26,26,30);
            label=new Label { ForeColor=Color.White, Font=new Font("Segoe UI",10,FontStyle.Bold), TextAlign=ContentAlignment.MiddleCenter, Dock=DockStyle.Fill, Padding=new Padding(8,4,8,4) };
            Controls.Add(label);
            Rectangle r=Screen.PrimaryScreen.Bounds; Location=new Point(r.Left+24,r.Bottom-64); Size=new Size(280,38);
            hideTimer=new System.Windows.Forms.Timer(); hideTimer.Interval=950; hideTimer.Tick+=delegate { hideTimer.Stop(); Opacity=0; };
            Shown+=delegate { BeginInvoke((Action)delegate { IntPtr h=Handle; int ex=Native.GetWindowLong(h,GWL_EXSTYLE); Native.SetWindowLong(h,GWL_EXSTYLE,ex|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TRANSPARENT); Opacity=0; Hide(); }); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        public void ShowText(string text) {
            if(IsDisposed) return;
            if(InvokeRequired) { try { BeginInvoke((Action)(()=>ShowText(text))); } catch {} return; }
            try { label.Text=text; Size=new Size(Math.Max(200,Math.Min(460,TextRenderer.MeasureText(text,label.Font).Width+28)),38); Rectangle r=Screen.PrimaryScreen.Bounds; Location=new Point(r.Left+24,r.Bottom-64); Opacity=0.84; Show(); BringToFront(); hideTimer.Stop(); hideTimer.Start(); } catch {}
        }
    }
    internal sealed class Situation {
        public bool HasMatch, HasPlayers;
        public int OwnerSlot=-1, NearestSlot=-1, EnemyCountNear4=0;
        public double BallDist=999, NearDist=999, NearAhead=999, NearSide=999;
        public string Info="no-match";
    }
    internal sealed class GameState {
        const uint MATCH_ADDR=0x025A9E68, PLAYER_ARRAY=0x025AA138, PAUSE_ADDR=0x0264A550; // pitchsize.lua / chaos.lua
        readonly DribbleForm owner; IntPtr h=IntPtr.Zero; uint pid=0; DateTime lastLog=DateTime.MinValue, lastDiagRead=DateTime.MinValue, gameStartUtc=DateTime.MinValue;
        uint diagBase=0;
        public string Info="fallback"; public int AttackSign=1;
        public GameState(DribbleForm o){ owner=o; }
        void RefreshDiagAddress() {
            if((DateTime.UtcNow-lastDiagRead)<TimeSpan.FromSeconds(2)) return;
            lastDiagRead=DateTime.UtcNow;
            try {
                string root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(owner.ConfigPath),"..",".."));
                string file=Path.Combine(root,"pitchsize_log.txt");
                if(!File.Exists(file)) { diagBase=0; return; }
                if(gameStartUtc!=DateTime.MinValue && File.GetLastWriteTimeUtc(file)<gameStartUtc.AddSeconds(-30)) { diagBase=0; return; }
                uint fresh=0;
                foreach(string line in File.ReadAllLines(file)) {
                    int at=line.IndexOf("corner block 0x",StringComparison.OrdinalIgnoreCase);
                    if(at<0) continue;
                    int start=at+15, end=start;
                    while(end<line.Length && Uri.IsHexDigit(line[end])) end++;
                    uint value;
                    if(end>start && UInt32.TryParse(line.Substring(start,end-start),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out value) && value>=0x00400000 && value<0x7B000000) fresh=value;
                }
                diagBase=fresh;
            } catch { diagBase=0; }
        }
        void Ensure() {
            IntPtr fg=Native.GetForegroundWindow(); uint fgPid=0; if(fg!=IntPtr.Zero) Native.GetWindowThreadProcessId(fg,out fgPid);
            if(h!=IntPtr.Zero && pid!=fgPid) { Native.CloseHandle(h); h=IntPtr.Zero; pid=0; }
            if(h!=IntPtr.Zero) return;
            foreach(string n in new string[]{"PES2017","PES2017-CPY"}) {
                try { Process[] ps=Process.GetProcessesByName(n); if(ps.Length>0) { h=Native.OpenProcess(0x0010,false,(uint)ps[0].Id); pid=(uint)ps[0].Id; gameStartUtc=ps[0].StartTime.ToUniversalTime(); break; } } catch {}
            }
        }
        bool RD(uint a,byte[] b){ UIntPtr got; return h!=IntPtr.Zero && Native.ReadProcessMemory(h,(IntPtr)a,b,(UIntPtr)b.Length,out got) && got.ToUInt64()==(ulong)b.Length; }
        uint DW(uint a){ byte[] b=new byte[4]; return RD(a,b)?BitConverter.ToUInt32(b,0):0; }
        byte RB(uint a){ byte[] b=new byte[1]; return RD(a,b)?b[0]:(byte)255; }
        float FL(uint a){ byte[] b=new byte[4]; return RD(a,b)?BitConverter.ToSingle(b,0):float.NaN; }
        bool IsNear(float v){ return !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 200f; }
        bool IsPlausible(float x,float z){ return IsNear(x) && IsNear(z) && (Math.Abs(x) > 0.05f || Math.Abs(z) > 0.05f); }
        public Situation Read(double fx,double fz) {
            Ensure(); Situation s=new Situation();
            if(h==IntPtr.Zero) { Info="no-handle"; s.Info=Info; return s; }
            uint match=DW(MATCH_ADDR);
            if(match==0) { Info="menu/no-match"; s.Info=Info; return s; }
            s.HasMatch=true; Info="match"; byte paused=RB(PAUSE_ADDR); if(paused==1){ Info="match(paused)"; s.Info=Info; return s; }
            List<double[]> players=new List<double[]>();
            for(int i=0;i<22;i++) {
                uint obj=DW(PLAYER_ARRAY + (uint)(i*4)); if(obj==0) continue;
                float x=FL(obj+0x580), z=FL(obj+0x588);
                if(!IsPlausible(x,z)) continue;
                players.Add(new double[]{i,x,z,obj});
            }
            // Slot 0 is the home goalkeeper; its X side tells us which way the home team attacks.
            double attackSign=1.0;
            foreach(var p in players) if((int)p[0]==0) { attackSign=p[1]<0?1.0:-1.0; break; }
            AttackSign=attackSign<0?-1:1;
            fx*=attackSign;
            // Resolve the actual ball and carrier from pitchsize.lua; no formation guess.
            RefreshDiagAddress();
            if(diagBase==0) { Info="match(no-ball-hook)"; s.Info=Info; return s; }
            uint ballObj=DW(diagBase+0x48);
            if(ballObj<0x00400000 || ballObj>=0x7B000000) { Info="match(ball-not-ready)"; s.Info=Info; return s; }
            float bx=FL(ballObj+0x70), bz=FL(ballObj+0x78);
            if(!IsPlausible(bx,bz)) { Info="match(ball-coords-invalid)"; s.Info=Info; return s; }
            double minX=99999,maxX=-99999,minZ=99999,maxZ=-99999;
            foreach(var p in players){ if(p[1]<minX)minX=p[1]; if(p[1]>maxX)maxX=p[1]; if(p[2]<minZ)minZ=p[2]; if(p[2]>maxZ)maxZ=p[2]; }
            double spread=Math.Max(maxX-minX,maxZ-minZ);
            if(spread<1.0) { Info="match(degenerate)"; s.Info=Info; return s; }
            double ballBest=99999; int ownerSlot=-1; double ox=0,oz=0;
            foreach(var p in players) {
                double dx=p[1]-bx, dz=p[2]-bz, dist=Math.Sqrt(dx*dx+dz*dz);
                if(dist<ballBest) { ballBest=dist; ownerSlot=(int)p[0]; ox=p[1]; oz=p[2]; }
            }
            if(ownerSlot<0 || ballBest>1.8) { Info="match(ball-not-controlled:"+ballBest.ToString("F1",CultureInfo.InvariantCulture)+"m)"; s.Info=Info; return s; }
            // Player 1 is the home side in this installation. Do not trigger while the opponent has possession.
            if(ownerSlot>10) { Info="opponent-possession"; s.Info=Info; return s; }
            bool homePossession=true;

            s.HasPlayers=true; s.OwnerSlot=ownerSlot; s.BallDist=ballBest;
            double best=99999; int near=-1; double na=0,ns=0; int enemyCountNear4=0;
            foreach(var p in players) {
                int slot=(int)p[0];
                if((homePossession && slot<=10) || (!homePossession && slot>10)) continue;
                double dx=p[1]-ox, dz=p[2]-oz, dist=Math.Sqrt(dx*dx+dz*dz);
                if(dist<=4.0) enemyCountNear4++;
                double ahead=dx*fx+dz*fz, side=dx*(-fz)+dz*fx;
                double angle=Math.Atan2(Math.Abs(side),Math.Max(0.001,ahead))*180.0/Math.PI;
                if(ahead<=0 || angle>60.0 || dist>20.0) continue;
                if(dist<best) { best=dist; near=slot; na=ahead; ns=side; }
            }
            if(near<0 || best>20.0) { s.HasPlayers=false; Info="match(no-opponent-in-front-20m)"; s.Info=Info; return s; }
            s.NearestSlot=near; s.NearDist=best; s.NearAhead=na; s.NearSide=ns; s.EnemyCountNear4=enemyCountNear4;
            s.Info="ball owner="+ownerSlot+" ("+ballBest.ToString("F1",CultureInfo.InvariantCulture)+"m) near="+best.ToString("F1",CultureInfo.InvariantCulture)+"m";
            Info=s.Info;
            DateTime now=DateTime.UtcNow;
            if((now-lastLog)>TimeSpan.FromSeconds(3)) { lastLog=now; owner.Log("context: "+Info+" players="+players.Count+" ball="+bx.ToString("F1",CultureInfo.InvariantCulture)+","+bz.ToString("F1",CultureInfo.InvariantCulture)+" opponent="+near+" ahead="+na.ToString("F1",CultureInfo.InvariantCulture)+" side="+ns.ToString("F1",CultureInfo.InvariantCulture)); }
            return s;
        }
        public void Close(){ if(h!=IntPtr.Zero){ Native.CloseHandle(h); h=IntPtr.Zero; } }
    }
    internal sealed class DribbleForm : Form {
        const int WM_HOTKEY=0x0312, MOD_NOREPEAT=0x4000, KEYUP=0x0002, SCANCODE=0x0008, EXTENDED=0x0001;
        const string Version="5.3.0";
        readonly string configPath,logPath; readonly int parentPid; internal string ConfigPath { get { return configPath; } }
        readonly Dictionary<string,KeyDef> keyMap=new Dictionary<string,KeyDef>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<ushort,KeyDef> defByVk=new Dictionary<ushort,KeyDef>();
        readonly Dictionary<ushort,int> pressed=new Dictionary<ushort,int>();
        readonly object gate=new object(); readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        readonly ToastForm toast; readonly NotifyIcon tray; readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem toggleItem, stateItem;
        readonly GameState game; readonly Random rnd=new Random();
        List<Macro> macros=new List<Macro>(); DateTime configStamp;
        bool registered=false, enabled=true, osd=true, smart=true, highRes=false;
        int stopVk=0x78, toggleVk=0x79, smartVk=0x20, cooldown=120; double speed=1.0, power=1.0;
        long lastFinishTicks=0; Thread worker=null; CancellationTokenSource cancel=null;

        public DribbleForm(string cfg,int ppid) {
            configPath=cfg; parentPid=ppid; logPath=Path.Combine(Path.GetDirectoryName(cfg),"one_button_dribble.log");
            InitKeys(); game=new GameState(this);
            Text="PES17 OneButtonDribble"; ShowInTaskbar=false; FormBorderStyle=FormBorderStyle.None; WindowState=FormWindowState.Minimized; Opacity=0; Width=1; Height=1;
            Shown+=delegate { BeginInvoke((Action)delegate { Hide(); }); };
            FormClosing+=delegate { StopMacro(); Unregister(); timer.Stop(); if(highRes) Native.timeEndPeriod(1); game.Close(); };
            tray=new NotifyIcon { Icon=SystemIcons.Application, Visible=true };
            toggleItem=new ToolStripMenuItem("Enable / Disable (F10)",null,delegate { ToggleEnabled(); });
            stateItem=new ToolStripMenuItem("Game state: --",null,delegate { });
            ToolStripMenuItem editItem=new ToolStripMenuItem("Open config (Notepad)",null,delegate { OpenFile(configPath); });
            ToolStripMenuItem logItem=new ToolStripMenuItem("Open log",null,delegate { OpenFile(logPath); });
            ToolStripMenuItem exitItem=new ToolStripMenuItem("Exit helper",null,delegate { tray.Visible=false; tray.Dispose(); Close(); });
            menu=new ContextMenuStrip(); menu.Items.AddRange(new ToolStripItem[]{toggleItem,stateItem,editItem,logItem,new ToolStripSeparator(),exitItem}); tray.ContextMenuStrip=menu; tray.DoubleClick+=delegate { ToggleEnabled(); };
            try { highRes=(Native.timeBeginPeriod(1)==0); } catch {}
            if(LoadConfig(false)) ApplyConfig(); else { UpdateTray(); Log("startup: bad config"); }
            timer.Interval=250; timer.Tick+=OnTimer; timer.Start(); IntPtr h=Handle; toast=new ToastForm();
            Log("helper ready v"+Version+"; macros="+macros.Count+" smart="+(smart?"on":"off")+" smartKey="+VkName(smartVk)+" stop="+VkName(stopVk)+" toggle="+VkName(toggleVk)+" timer1ms="+(highRes?"on":"off"));
        }
        void InitKeys() {
            Add("R",0x52,false); Add("F",0x46,false); Add("RCTRL",0xA3,true); Add("LCTRL",0xA2,false); Add("LSHIFT",0xA0,false); Add("RSHIFT",0xA1,false); Add("LALT",0xA4,false); Add("RALT",0xA5,true);
            Add("NUMPAD0",0x60,false); for(int i=1;i<=9;i++) Add("NUMPAD"+i,(ushort)(0x60+i),false);
            Add("UP",0x26,true); Add("DOWN",0x28,true); Add("LEFT",0x25,true); Add("RIGHT",0x27,true);
            Add("TAB",0x09,false); Add("CAPSLOCK",0x14,false); Add("SPACE",0x20,false); Add("BACKTICK",0xC0,false); Add("MINUS",0xBD,false); Add("EQUALS",0xBB,false);
            Add("LBRACKET",0xDB,false); Add("RBRACKET",0xDD,false); Add("BACKSLASH",0xDC,false); Add("SEMICOLON",0xBA,false); Add("QUOTE",0xDE,false); Add("COMMA",0xBC,false); Add("PERIOD",0xBE,false); Add("SLASH",0xBF,false);
            Add("ENTER",0x0D,false); Add("ESC",0x1B,false); Add("BACKSPACE",0x08,false); Add("INSERT",0x2D,true); Add("HOME",0x24,true); Add("END",0x23,true); Add("PGUP",0x21,true); Add("PGDN",0x22,true); Add("DEL",0x2E,true);
            for(int i=1;i<=12;i++) Add("F"+i,(ushort)(0x70+i),false); for(char c='A';c<='Z';c++) Add(c.ToString(),(ushort)c,false); for(char c='0';c<='9';c++) Add(c.ToString(),(ushort)c,false);
        }
        void Add(string name,ushort vk,bool ext){ KeyDef d=new KeyDef{Vk=vk,Extended=ext}; keyMap[name]=d; defByVk[vk]=d; }
        KeyDef Map(string n){ KeyDef d; if(!keyMap.TryGetValue(n.Trim(),out d)) throw new InvalidDataException("Unsupported key: "+n); return d; }
        int Clamp(int v,int lo,int hi){ return v<lo?lo:(v>hi?hi:v); }
        string VkName(int vk){ KeyDef d; return defByVk.TryGetValue((ushort)vk,out d)?FindName(d):"VK="+vk; }
        string FindName(KeyDef d){ foreach(var kv in keyMap) if(kv.Value.Vk==d.Vk) return kv.Key; return d.Vk.ToString(CultureInfo.InvariantCulture); }
        bool Held(int vk){ return ((ushort)Native.GetAsyncKeyState(vk)&0x8000)!=0; }
        string[] HeldDirection(){ List<string> d=new List<string>(); if(Held(0x26)) d.Add("UP"); else if(Held(0x28)) d.Add("DOWN"); if(Held(0x25)) d.Add("LEFT"); else if(Held(0x27)) d.Add("RIGHT"); return d.ToArray(); }
        KeyDef[] ResolveKeys(string[] names) {
            List<KeyDef> list=new List<KeyDef>(); string[] dir=HeldDirection();
            bool attackRight=game.AttackSign>=0;
            foreach(string raw in names) { string n=raw.Trim();
                if(n.Equals("@LS",StringComparison.OrdinalIgnoreCase)) { if(dir.Length==0) list.Add(keyMap["UP"]); else foreach(string s in dir) list.Add(keyMap[s]); }
                else if(n.Equals("@RS",StringComparison.OrdinalIgnoreCase)) { if(dir.Length==0) list.Add(keyMap["R"]); else foreach(string s in dir) list.Add(keyMap[s=="UP"?"NUMPAD0":(s=="DOWN"?"RCTRL":(s=="LEFT"?"R":"F"))]); }
                else if(n.Equals("@RSLEFT",StringComparison.OrdinalIgnoreCase)) list.Add(keyMap[attackRight?"RCTRL":"NUMPAD0"]);
                else if(n.Equals("@RSRIGHT",StringComparison.OrdinalIgnoreCase)) list.Add(keyMap[attackRight?"NUMPAD0":"RCTRL"]);
                else if(n.Equals("@LSDOWNFWD",StringComparison.OrdinalIgnoreCase)) { list.Add(keyMap["DOWN"]); list.Add(keyMap[attackRight?"RIGHT":"LEFT"]); }
                else if(n.Equals("@LSUPFWD",StringComparison.OrdinalIgnoreCase)) { list.Add(keyMap["UP"]); list.Add(keyMap[attackRight?"RIGHT":"LEFT"]); }
                else list.Add(Map(n)); }
            return list.ToArray();
        }
        string[] ParseNames(string text){ string[] names=text.Split('+'); foreach(string n in names){ string t=n.Trim(); if(!t.Equals("@LS",StringComparison.OrdinalIgnoreCase) && !t.Equals("@RS",StringComparison.OrdinalIgnoreCase) && !t.Equals("@RSLEFT",StringComparison.OrdinalIgnoreCase) && !t.Equals("@RSRIGHT",StringComparison.OrdinalIgnoreCase) && !t.Equals("@LSDOWNFWD",StringComparison.OrdinalIgnoreCase) && !t.Equals("@LSUPFWD",StringComparison.OrdinalIgnoreCase)) Map(t); } return names; }

        bool LoadConfig(bool report) {
            try {
                int stop=0x78,toggle=0x79,smartk=0x20,cool=120; double spd=1.0,pwr=1.0; bool showOsd=true,smartOn=true;
                List<Macro> parsed=new List<Macro>(); Dictionary<int,string> labels=new Dictionary<int,string>();
                foreach(string line in File.ReadAllLines(configPath)) {
                    string s=line.Trim(); if(s.Length==0||s.StartsWith("#")) continue; int eq=s.IndexOf('='); if(eq<1) continue;
                    string k=s.Substring(0,eq).Trim(), v=s.Substring(eq+1).Trim();
                    if(k.Equals("stop",StringComparison.OrdinalIgnoreCase)) { stop=Map(v).Vk; continue; }
                    if(k.Equals("toggle",StringComparison.OrdinalIgnoreCase)) { toggle=v.Equals("none",StringComparison.OrdinalIgnoreCase)?0:Map(v).Vk; continue; }
                    if(k.Equals("smartkey",StringComparison.OrdinalIgnoreCase)) { smartk=v.Equals("none",StringComparison.OrdinalIgnoreCase)?0:Map(v).Vk; continue; }
                    if(k.Equals("smart",StringComparison.OrdinalIgnoreCase)) { smartOn=!(v=="0"||v.Equals("false",StringComparison.OrdinalIgnoreCase)); continue; }
                    if(k.Equals("cooldown",StringComparison.OrdinalIgnoreCase)) { int n; if(!Int32.TryParse(v,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)) throw new InvalidDataException("bad cooldown"); cool=Clamp(n,0,2000); continue; }
                    if(k.Equals("speed",StringComparison.OrdinalIgnoreCase)) { double n; if(!Double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out n)) throw new InvalidDataException("bad speed"); spd=Clamp((int)Math.Round(n*100),30,300)/100.0; continue; }
                    if(k.Equals("power",StringComparison.OrdinalIgnoreCase)) { double n; if(!Double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out n)) throw new InvalidDataException("bad power"); pwr=Clamp((int)Math.Round(n*100),50,200)/100.0; continue; }
                    if(k.Equals("osd",StringComparison.OrdinalIgnoreCase)) { showOsd=!(v=="0"||v.Equals("false",StringComparison.OrdinalIgnoreCase)); continue; }
                    if(k.Equals("label",StringComparison.OrdinalIgnoreCase)) { string[] lp=v.Split('|'); if(lp.Length!=2) continue; labels[Map(lp[0]).Vk]=lp[1].Trim(); continue; }
                    if(!k.Equals("macro",StringComparison.OrdinalIgnoreCase)) continue;
                    string[] halves=v.Split(new string[]{"||"},StringSplitOptions.None); if(halves.Length>2) throw new InvalidDataException("bad macro");
                    string[] parts=halves[0].Split('|'); if(parts.Length!=2) throw new InvalidDataException("macro format: macro=KEY|step[;step][||base]");
                    Macro m=new Macro(); m.Vk=Map(parts[0]).Vk; string label; m.Label=labels.TryGetValue(m.Vk,out label)?label:VkName(m.Vk);
                    foreach(string item in parts[1].Split(';')) { string[] p=item.Split(','); if(p.Length!=3) throw new InvalidDataException("bad step"); int hold,gap; if(!Int32.TryParse(p[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out hold)||!Int32.TryParse(p[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out gap)) throw new InvalidDataException("bad timing"); int h2=Clamp((int)Math.Round(hold*spd*power),20,1800); int g2=Clamp((int)Math.Round(gap*spd*Math.Max(0.5,1.0-(power-1.0)*0.35)),0,1000); m.Steps.Add(new Step{Names=ParseNames(p[0]),Hold=h2,Gap=g2}); }
                    if(halves.Length==2 && halves[1].Trim().Length>0) m.BaseNames=ParseNames(halves[1]);
                    if(m.Steps.Count==0) throw new InvalidDataException("empty macro"); parsed.Add(m);
                }
                if(parsed.Count==0) throw new InvalidDataException("No macros configured");
                stopVk=stop; toggleVk=toggle; smartVk=smartk; cooldown=cool; speed=spd; power=pwr; osd=showOsd; smart=smartOn; macros=parsed; configStamp=File.GetLastWriteTimeUtc(configPath);
                if(report) Log("config reloaded: macros="+macros.Count+" speed="+spd+" power="+pwr); return true;
            } catch(Exception ex) { Log(report?"config reload failed (kept previous): "+ex.Message:"config load error: "+ex.Message); return false; }
        }
        void ApplyConfig(){ StopMacro(); Unregister(); UpdateTray(); if(IsPesForeground()) Register(); Log("config applied: macros="+macros.Count+" smart="+(smart?"on":"off")+" smartKey="+VkName(smartVk)+" speed="+speed.ToString(CultureInfo.InvariantCulture)+" power="+power.ToString(CultureInfo.InvariantCulture)); }

        void OnTimer(object sender,EventArgs e) {
            bool alive=false; try { using(Process p=Process.GetProcessById(parentPid)) alive=!p.HasExited; } catch {}
            if(!alive) { StopMacro(); Close(); return; }
            try { DateTime stamp=File.GetLastWriteTimeUtc(configPath); if(stamp!=configStamp) { if(LoadConfig(true)) ApplyConfig(); } } catch {}
            bool fg=IsPesForeground(); if(fg) game.Read(1.0,0.0); if(fg && !registered) Register(); else if(!fg && registered) { Unregister(); StopMacro(); }
            UpdateTray();
        }
        void Register() {
            IntPtr h=Handle; HashSet<int> used=new HashSet<int>(); int id=1; bool ok=true;
            if(toggleVk>0 && !used.Contains(toggleVk)) { if(!Native.RegisterHotKey(h,0,MOD_NOREPEAT,(uint)toggleVk)) ok=false; else used.Add(toggleVk); }
            if(ok && smart && smartVk>0 && !used.Contains(smartVk)) { if(!Native.RegisterHotKey(h,200,MOD_NOREPEAT,(uint)smartVk)) ok=false; else used.Add(smartVk); }
            if(ok) foreach(Macro m in macros) { if(used.Contains(m.Vk)) continue; if(!Native.RegisterHotKey(h,id,MOD_NOREPEAT,(uint)m.Vk)) { ok=false; break; } used.Add(m.Vk); id++; }
            if(ok) { if(used.Contains(stopVk)) ok=false; else if(!Native.RegisterHotKey(h,100,MOD_NOREPEAT,(uint)stopVk)) ok=false; else used.Add(stopVk); }
            if(ok) { registered=true; Log("hotkeys active (enabled="+enabled+")"); } else { UnregisterForce(); registered=false; Log("hotkey registration failed: "+Marshal.GetLastWin32Error()); }
        }
        void UnregisterForce(){ IntPtr h=Handle; Native.UnregisterHotKey(h,0); Native.UnregisterHotKey(h,100); Native.UnregisterHotKey(h,200); for(int i=1;i<=macros.Count;i++) Native.UnregisterHotKey(h,i); }
        void Unregister(){ if(!registered) return; UnregisterForce(); registered=false; }
        internal bool IsPesForeground(){ IntPtr h=Native.GetForegroundWindow(); if(h==IntPtr.Zero) return false; uint pid2; Native.GetWindowThreadProcessId(h,out pid2); if(pid2==0) return false; try { using(Process p=Process.GetProcessById((int)pid2)) { string n=p.ProcessName; return n.Equals("PES2017",StringComparison.OrdinalIgnoreCase)||n.Equals("PES2017-CPY",StringComparison.OrdinalIgnoreCase); } } catch { return false; } }
        protected override void WndProc(ref Message msg) {
            if(msg.Msg==WM_HOTKEY) { int id=msg.WParam.ToInt32();
                if(id==0) ToggleEnabled();
                else if(id==100) { StopMacro(); Log("stop hotkey pressed"); }
                else if(id==200) TriggerSmart();
                else if(id>=1 && id<=macros.Count && enabled) StartMacro(macros[id-1], null);
                return; }
            base.WndProc(ref msg);
        }
        void ToggleEnabled(){ enabled=!enabled; if(!enabled) StopMacro(); Unregister(); if(IsPesForeground()) Register(); UpdateTray(); Log(enabled?"macros enabled":"macros disabled"); if(osd) toast.ShowText(enabled?"Dribble macros: ON":"Dribble macros: OFF"); }
        void UpdateTray(){ try { tray.Text="PES17 One Button Dribble v"+Version+" — "+(enabled?"ON":"OFF"); toggleItem.Text=enabled?"Disable macros (F10)":"Enable macros (F10)"; stateItem.Text="Game state: "+game.Info; } catch {} }
        void OpenFile(string path){ try { Process.Start(new ProcessStartInfo("notepad.exe","\""+path+"\"")); } catch(Exception ex) { Log("open file error: "+ex.Message); } }

        void TriggerSmart() {
            if(!enabled || !IsPesForeground()) return;
            string[] dir=HeldDirection();
            double fx=1,fz=0; // default forward (towards opponent goal proxy)
            if(dir.Length>0){ fx=0;fz=0; foreach(string s in dir){ if(s=="UP") fx+=1; if(s=="DOWN") fx-=1; if(s=="LEFT") fz-=1; if(s=="RIGHT") fz+=1; } double len=Math.Sqrt(fx*fx+fz*fz); if(len>0){fx/=len; fz/=len;} }
            Situation sit=game.Read(fx,fz);
            Macro m=PickSmart(sit,dir);

            StartMacro(m, sit);
        }
        Macro ByLabel(string part) {
            string target=part;
            if(part.Equals("Out & In",StringComparison.OrdinalIgnoreCase)) target="Flip Flap";
            foreach(Macro m in macros) if(m.Label!=null && m.Label.Equals(target,StringComparison.OrdinalIgnoreCase) && m.Steps!=null && m.Steps.Count>0) return m;
            Log("smart selection unavailable: "+part);
            return null;
        }
        Macro PickSmart(Situation s,string[] dir) {
            // Data-driven safety gates based on the active Gameplay Efootball 22 CPK:
            // dribble enemy search radius=20m, offensive cone=60deg;
            // native feint ball-distance limits are mostly 1.0-1.5m;
            // Double Touch defender window=0.5-2.2m; Elastico window=2.0-5.0m.
            bool trust = s!=null && s.HasMatch && s.HasPlayers && s.NearDist<=20.0;
            if(s!=null && s.Info=="match(paused)") return null;
            if(s==null || !s.HasMatch) return null;
            if(!trust) {
                Log("smart skipped: context unavailable ("+(s==null?"null":s.Info)+")");
                return null;
            }
            if(s.BallDist>1.8) { Log("smart skipped: ball not tight ("+s.BallDist.ToString("F2",CultureInfo.InvariantCulture)+"m)"); return null; }
            if(s.NearDist<0.5 || s.NearDist>5.0) { Log("smart skipped: defender outside native dribble window ("+s.NearDist.ToString("F2",CultureInfo.InvariantCulture)+"m)"); return null; }
            if(s.EnemyCountNear4>2) { Log("smart skipped: crowded lane (enemies within 4m="+s.EnemyCountNear4+")"); return null; }
            double d=s.NearDist, ahead=s.NearAhead, side=Math.Abs(s.NearSide);
            if(ahead<=0.0) return null;
            double angle=Math.Atan2(side,Math.Max(0.001,ahead))*180.0/Math.PI;
            // Close, frontal pressure: Double Touch's native 0.5-2.2m window.
            if(d<=2.2) return angle<=45.0 ? ByLabel("Double Touch") : ByLabel("Draw & Open");
            // Mid-range pressure: choose the matching diagonal feint, not a random cycle.
            if(d<=3.0) return angle<=45.0 ? ByLabel("In & Out") : ByLabel("L Feint");
            // Outer edge of the game's normal 1.5-5m dribble decision circle.
            if(d<=5.0) return angle<=60.0 ? ByLabel("Flip Flap") : ByLabel("Draw & Open");
            return null;
        }
        void StartMacro(Macro m, Situation sit) {
            if(m==null) return;
            if(!IsPesForeground()) return;
            long now=DateTime.UtcNow.Ticks; if(cooldown>0 && lastFinishTicks>0 && (now-lastFinishTicks)<cooldown*TimeSpan.TicksPerMillisecond) return;
            lock(gate) {
                if(worker!=null && worker.IsAlive) return;
                cancel=new CancellationTokenSource(); CancellationToken t=cancel.Token;
                worker=new Thread(()=>RunMacro(m,t)); worker.IsBackground=true; worker.Start();
            }
            string info = sit==null?"":(" ["+sit.Info+"]");
            Log("skill started: "+m.Label+" (VK="+m.Vk+")"+info);
            if(osd) toast.ShowText(m.Label + (sit!=null && sit.HasPlayers?("  • "+sit.NearDist.ToString("F1",CultureInfo.InvariantCulture)+"m"):""));
        }
        void RunMacro(Macro m,CancellationToken t) {
            try {
                if(m.BaseNames!=null && m.BaseNames.Length>0) { if(t.IsCancellationRequested || !IsPesForeground()) return; SendKeys(ResolveKeys(m.BaseNames),false); }
                foreach(Step s in m.Steps) {
                    if(t.IsCancellationRequested || !IsPesForeground()) break;
                    KeyDef[] down=ResolveKeys(s.Names); SendKeys(down,false);
                    if(t.WaitHandle.WaitOne(s.Hold)) break;
                    SendKeys(down,true);
                    if(s.Gap>0 && t.WaitHandle.WaitOne(s.Gap)) break;
                }
            } catch(Exception ex) { Log("input error: "+ex.Message); }
            finally { ReleaseAll(); lock(gate){ lastFinishTicks=DateTime.UtcNow.Ticks; } Log(t.IsCancellationRequested?"skill stopped":"skill finished"); }
        }
        void StopMacro(){ lock(gate){ if(cancel!=null) cancel.Cancel(); } ReleaseAll(); }
        void ReleaseAll(){ ushort[] keys; lock(gate){ keys=new ushort[pressed.Count]; pressed.Keys.CopyTo(keys,0); pressed.Clear(); } foreach(ushort vk in keys){ KeyDef d; if(!defByVk.TryGetValue(vk,out d)) d=new KeyDef{Vk=vk}; try{ SendOne(d,true);}catch{} } }
        void SendKeys(KeyDef[] keys,bool up) {
            List<KeyDef> unique=new List<KeyDef>(); HashSet<ushort> seen=new HashSet<ushort>(); foreach(KeyDef d in keys) if(seen.Add(d.Vk)) unique.Add(d);
            List<Native.INPUT> inputs=new List<Native.INPUT>();
            foreach(KeyDef d in unique) { bool send=false; lock(gate){ int c; if(up){ if(pressed.TryGetValue(d.Vk,out c)){ if(c<=1){ pressed.Remove(d.Vk); send=true; } else pressed[d.Vk]=c-1; } } else { pressed.TryGetValue(d.Vk,out c); pressed[d.Vk]=c+1; if(c==0) send=true; } }
                if(send){ uint sc=Native.MapVirtualKey(d.Vk,0); if(sc==0) throw new InvalidOperationException("No scan code for VK "+d.Vk); Native.INPUT x=new Native.INPUT(); x.type=1; x.u.ki=new Native.KEYBDINPUT{wVk=0,wScan=(ushort)sc,dwFlags=(uint)(SCANCODE|(d.Extended?EXTENDED:0)|(up?KEYUP:0)),time=0,dwExtraInfo=UIntPtr.Zero}; inputs.Add(x); } }
            if(inputs.Count>0){ uint sent=Native.SendInput((uint)inputs.Count,inputs.ToArray(),Marshal.SizeOf(typeof(Native.INPUT))); if(sent!=(uint)inputs.Count) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
        }
        void SendOne(KeyDef d,bool up){ SendKeys(new KeyDef[]{d},up); }
        internal void Log(string s){ try { FileInfo fi=new FileInfo(logPath); if(fi.Exists && fi.Length>200000){ string old=logPath+".old"; if(File.Exists(old)) File.Delete(old); File.Move(logPath,old);} File.AppendAllText(logPath,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+s+Environment.NewLine);} catch {} }
    }
    internal static class Program {
        [STAThread] static void Main(string[] args) {
            if(args.Length<2) return; int pid; if(!Int32.TryParse(args[1],out pid)) return;
            bool created; using(Mutex m=new Mutex(true,"Local\\PES17_OneButtonDribble",out created)) { if(!created) return;
                try { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new DribbleForm(args[0],pid)); }
                catch(Exception ex) { try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(args[0]),"one_button_dribble.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+"startup error: "+ex.Message+Environment.NewLine); } catch {} }
            }
        }
    }
}