using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace LinguaJet {
    // Keep only the state needed for two distinct Copy presses. No key log,
    // no RegisterHotKey ownership of Ctrl+C, and no synthetic input.
    internal sealed class CopyGesture {
        internal const uint Interval=600;
        internal const int C=0x43;
        bool down,armed,cooling;
        uint first,triggered,baseline;
        IntPtr origin;
        internal uint Baseline {get{return baseline;}}
        internal void Interrupt(){armed=false;}
        internal bool Feed(int key,bool release,bool control,bool otherModifier,uint tick,IntPtr window,uint sequence){
            if(key!=C){
                if(!release && key!=0x11 && key!=0xa2 && key!=0xa3)Interrupt();
                return false;
            }
            if(release){down=false;return false;}
            if(down)return false;
            down=true;
            if(!control || otherModifier || window==IntPtr.Zero){Interrupt();return false;}
            if(cooling && unchecked(tick-triggered)<=Interval)return false;
            cooling=false;
            if(armed && window==origin && unchecked(tick-first)<=Interval){
                armed=false;cooling=true;triggered=tick;
                return true;
            }
            first=tick;origin=window;baseline=sequence;armed=true;
            return false;
        }
    }

    // Called only for a completed gesture. A busy clipboard is retried for a
    // short time. Never clear, replace, or restore the user's clipboard.
    internal sealed class FreshCopy {
        internal const int Limit=200000;
        internal readonly Func<IntPtr> Foreground;
        readonly Func<uint> sequence;
        readonly Func<IntPtr,string> read;
        internal FreshCopy(Func<IntPtr> front,Func<uint> counter,Func<IntPtr,string> reader){
            Foreground=front;sequence=counter;read=reader;
        }
        internal string TryRead(IntPtr origin,uint before){
            uint now=sequence();
            if(origin==IntPtr.Zero || Foreground()!=origin || now==0 || before==0 || now==before)return null;
            string text=read(origin);
            if(now!=sequence() || Foreground()!=origin || text==null || text.Length>Limit || String.IsNullOrWhiteSpace(text))return null;
            return text;
        }
    }

    internal sealed class CopyShortcut : IDisposable {
        const uint Sink=0x100,Remove=1;
        const int Input=0xff;
        readonly CopyGesture gesture=new CopyGesture();
        readonly FreshCopy clipboard;
        readonly Func<string,Task> onText;
        readonly Func<bool> enabled;
        HwndSource listener;
        bool disposed;
        int ticket;
        internal CopyShortcut(Func<string,Task> callback,Func<bool> active,FreshCopy source=null){
            onText=callback;enabled=active;
            clipboard=source??new FreshCopy(GetForegroundWindow,GetClipboardSequenceNumber,ReadUnicode);
        }
        internal void Start(){
            if(disposed)throw new ObjectDisposedException("CopyShortcut");
            if(listener!=null)return;
            listener=new HwndSource(new HwndSourceParameters("LinguaJet.Copy") {
                ParentWindow=new IntPtr(-3),Width=0,Height=0,WindowStyle=0
            });
            listener.AddHook(Receive);
            if(!Register(listener.Handle,Sink)){
                var error=new Win32Exception(Marshal.GetLastWin32Error());
                listener.Dispose();listener=null;throw error;
            }
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;ticket++;
            if(listener==null)return;
            Register(IntPtr.Zero,Remove);
            listener.RemoveHook(Receive);
            listener.Dispose();listener=null;
        }
        static bool Register(IntPtr target,uint flags){
            var device=new Device{Page=1,Usage=6,Flags=flags,Target=target};
            return RegisterRawInputDevices(ref device,1,(uint)Marshal.SizeOf(typeof(Device)));
        }
        static bool Pressed(int vk){return (GetAsyncKeyState(vk)&0x8000)!=0;}
        bool ctrlLeft,ctrlRight;
        IntPtr Receive(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
            if(msg!=Input || disposed)return IntPtr.Zero;
            RawKey packet;
            uint size=(uint)Marshal.SizeOf(typeof(RawKey)),header=(uint)(8+IntPtr.Size*2);
            if(GetRawInputData(l,0x10000003,out packet,ref size,header)!=header+16 || packet.Type!=1)return IntPtr.Zero;
            int key=packet.VKey;
            bool up=(packet.Flags&1)!=0;
            if(key==0x11 || key==0xa2 || key==0xa3){
                if((packet.Flags&2)!=0 || key==0xa3)ctrlRight=!up;else ctrlLeft=!up;
                return IntPtr.Zero;
            }
            if(key!=CopyGesture.C){
                if(!up){gesture.Interrupt();ticket++;}
                return IntPtr.Zero;
            }
            if(up){gesture.Feed(key,true,false,false,0,IntPtr.Zero,0);return IntPtr.Zero;}
            bool ctrl=ctrlLeft || ctrlRight || Pressed(0x11);
            if(!ctrl || !enabled()){
                gesture.Interrupt();ticket++;
                return IntPtr.Zero;
            }
            IntPtr front=GetForegroundWindow();
            bool modifier=Pressed(0x10)||Pressed(0x12)||Pressed(0x5b)||Pressed(0x5c);
            if(gesture.Feed(key,false,ctrl,modifier,GetMessageTime(),front,GetClipboardSequenceNumber()))
                Dispatch(front,gesture.Baseline);
            return IntPtr.Zero; // The foreground app still receives both normal copies.
        }
        async void Dispatch(IntPtr front,uint before){
            try{await Deliver(front,before);}
            catch(Exception){ /* A disappearing clipboard owner must not terminate the desktop. */ }
        }
        internal async Task Deliver(IntPtr front,uint before){
            int id=++ticket;
            for(int attempt=0;attempt<10;attempt++){
                await Task.Delay(35);
                if(disposed || id!=ticket || !enabled() || clipboard.Foreground()!=front)return;
                string text=await Task.Run(()=>clipboard.TryRead(front,before));
                if(disposed || id!=ticket || !enabled() || clipboard.Foreground()!=front)return;
                if(text==null)continue;
                await onText(text);
                return;
            }
        }
        static string ReadUnicode(IntPtr front){
            if(!OpenClipboard(IntPtr.Zero))return null;
            try{
                uint pid,owner;
                if(GetWindowThreadProcessId(front,out pid)==0 ||
                   GetWindowThreadProcessId(GetClipboardOwner(),out owner)==0 || owner!=pid ||
                   !IsClipboardFormatAvailable(13))return null;
                IntPtr handle=GetClipboardData(13); // CF_UNICODETEXT
                if(handle==IntPtr.Zero)return null;
                ulong bytes=GlobalSize(handle).ToUInt64();
                if(bytes<2 || bytes>2UL*(FreshCopy.Limit+1)+64)return null;
                IntPtr start=GlobalLock(handle);
                if(start==IntPtr.Zero)return null;
                try{
                    string text=Marshal.PtrToStringUni(start,(int)(bytes/2));
                    int end=text.IndexOf('\0');
                    return end<0?null:text.Substring(0,end);
                }finally{GlobalUnlock(handle);}
            }finally{CloseClipboard();}
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Device {public ushort Page,Usage; public uint Flags;public IntPtr Target;}
        [StructLayout(LayoutKind.Sequential)]
        struct RawKey {
            public uint Type,Size;
            public IntPtr Device,Param;
            public ushort Scan,Flags,Reserved,VKey;
            public uint Message,Extra;
        }
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterRawInputDevices(ref Device d,uint count,uint size);
        [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr h,uint cmd,out RawKey packet,ref uint size,uint header);
        [DllImport("user32.dll")]static extern uint GetMessageTime();
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool CloseClipboard();
        [DllImport("user32.dll")]static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")]static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")]static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr handle);
    }
}
