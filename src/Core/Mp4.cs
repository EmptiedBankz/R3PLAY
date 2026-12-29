using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace R3.Core
{
    public sealed class Mp4 : IDisposable
    {
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateAttributes(out IntPtr made, int size);
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMediaType(out IntPtr made);
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMemoryBuffer(int size, out IntPtr made);
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateSample(out IntPtr made);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL(string file, IntPtr stream, IntPtr settings, out IntPtr made);
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoInitializeEx(IntPtr reserved, int kind);
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoUninitialize();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Bare(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int TakesInt(IntPtr self, int a);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int TakesLong(IntPtr self, long a);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int TakesPointer(IntPtr self, IntPtr a);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int KeyInt(IntPtr self, ref Guid key, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int KeyLong(IntPtr self, ref Guid key, long value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int KeyGuid(IntPtr self, ref Guid key, ref Guid value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Locks(IntPtr self, out IntPtr data, IntPtr most, IntPtr now);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AddsStream(IntPtr self, IntPtr type, out int stream);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetsInput(IntPtr self, int stream, IntPtr type, IntPtr settings);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Writes(IntPtr self, int stream, IntPtr sample);

        private static readonly Dictionary<(IntPtr, Type), Delegate> known = new Dictionary<(IntPtr, Type), Delegate>();
        private static T Call<T>(IntPtr thing, int place) where T : Delegate
        {
            IntPtr entry = Marshal.ReadIntPtr(Marshal.ReadIntPtr(thing), place * IntPtr.Size);
            lock (known)
            {
                if (!known.TryGetValue((entry, typeof(T)), out Delegate d)) known[(entry, typeof(T))] = d = Marshal.GetDelegateForFunctionPointer<T>(entry);
                return (T)d;
            }
        }

        private static void Must(int result, string what)
        {
            if (result < 0) throw new InvalidOperationException($"Windows could not {what} (0x{result:X8}).");
        }

        private static void Free(ref IntPtr thing) { if (thing != IntPtr.Zero) Call<Bare>(thing, 2)(thing); thing = IntPtr.Zero; }

        private static Guid Kind(string head) => new Guid(head + "-0000-0010-8000-00aa00389b71");
        private static readonly Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Minor = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            Bitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            Size = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            PixelShape = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"),
            Matrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"), Primaries = new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935"),
            Transfer = new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93"), Nominal = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"),
            Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SampleRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            SampleBits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Block = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"),
            ByteRate = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        private static readonly Guid Video = Kind("73646976"), Audio = Kind("73647561"), H264 = Kind("34363248"), Nv12 = Kind("3231564e"), Pcm = Kind("00000001"), Aac = Kind("00001610");

        private static void Put(IntPtr type, Guid key, int value) => Must(Call<KeyInt>(type, 21)(type, ref key, value), "describe the video");
        private static void Put(IntPtr type, Guid key, int high, int low) => Must(Call<KeyLong>(type, 22)(type, ref key, ((long)high << 32) | (uint)low), "describe the video");
        private static void Put(IntPtr type, Guid key, Guid value) => Must(Call<KeyGuid>(type, 24)(type, ref key, ref value), "describe the video");

        private readonly int fps, rate;
        private IntPtr writer;
        private int picture, sound = -1;
        private long frames, heard;
        private bool started, ready;

        public Mp4(string file, int width, int height, int fps, int bits, int rate)
        {
            this.fps = fps; this.rate = rate;
            ready = CoInitializeEx(IntPtr.Zero, 0) >= 0;
            try
            {
                Must(MFStartup(0x20070, 0), "start its video encoder");
                started = true;
                Must(MFCreateSinkWriterFromURL(file, IntPtr.Zero, IntPtr.Zero, out writer), "create the video file");
                IntPtr outside = Picture(H264, width, height), inside = IntPtr.Zero;
                try
                {
                    Put(outside, Bitrate, bits); Put(outside, Profile, 100);
                    Must(Call<AddsStream>(writer, 3)(writer, outside, out picture), "make a video of this size");
                    inside = Picture(Nv12, width, height);
                    Must(Call<SetsInput>(writer, 4)(writer, picture, inside, IntPtr.Zero), "make a video of this size");
                }
                finally { Free(ref outside); Free(ref inside); }
                if (rate > 0)
                {
                    IntPtr packed = Sounds(Aac), plain = IntPtr.Zero;
                    try
                    {
                        Put(packed, ByteRate, 24000);
                        Must(Call<AddsStream>(writer, 3)(writer, packed, out sound), "add the sound");
                        plain = Sounds(Pcm);
                        Put(plain, Block, 4); Put(plain, ByteRate, rate * 4);
                        Must(Call<SetsInput>(writer, 4)(writer, sound, plain, IntPtr.Zero), "add the sound");
                    }
                    finally { Free(ref packed); Free(ref plain); }
                }
                Must(Call<Bare>(writer, 5)(writer), "start the video");
            }
            catch { Dispose(); throw; }
        }

        private IntPtr Picture(Guid kind, int width, int height)
        {
            Must(MFCreateMediaType(out IntPtr type), "describe the video");
            Put(type, Major, Video); Put(type, Minor, kind);
            Put(type, Size, width, height); Put(type, FrameRate, fps, 1); Put(type, PixelShape, 1, 1); Put(type, Interlace, 2);
            Put(type, Matrix, 1); Put(type, Primaries, 2); Put(type, Transfer, 5); Put(type, Nominal, 2);
            return type;
        }

        private IntPtr Sounds(Guid kind)
        {
            Must(MFCreateMediaType(out IntPtr type), "describe the sound");
            Put(type, Major, Audio); Put(type, Minor, kind);
            Put(type, Channels, 2); Put(type, SampleRate, rate); Put(type, SampleBits, 16);
            return type;
        }

        public void Add(byte[] nv12, int length)
        {
            long from = frames * 10000000 / fps, to = ++frames * 10000000 / fps;
            Write(picture, from, to - from, length, data => Marshal.Copy(nv12, 0, data, length));
        }

        public void Add(short[] stereo)
        {
            if (sound < 0 || stereo.Length == 0) return;
            long from = heard * 10000000 / rate;
            heard += stereo.Length / 2;
            Write(sound, from, heard * 10000000 / rate - from, stereo.Length * 2, data => Marshal.Copy(stereo, 0, data, stereo.Length));
        }

        private void Write(int stream, long time, long lasts, int length, Action<IntPtr> fill)
        {
            IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
            try
            {
                Must(MFCreateMemoryBuffer(length, out buffer), "find memory for the video");
                Must(Call<Locks>(buffer, 3)(buffer, out IntPtr data, IntPtr.Zero, IntPtr.Zero), "use memory for the video");
                fill(data);
                Must(Call<Bare>(buffer, 4)(buffer), "use memory for the video");
                Must(Call<TakesInt>(buffer, 6)(buffer, length), "use memory for the video");
                Must(MFCreateSample(out sample), "add a frame");
                Must(Call<TakesPointer>(sample, 42)(sample, buffer), "add a frame");
                Must(Call<TakesLong>(sample, 36)(sample, time), "add a frame");
                Must(Call<TakesLong>(sample, 38)(sample, lasts), "add a frame");
                Must(Call<Writes>(writer, 6)(writer, stream, sample), "write the video. Is the disk full?");
            }
            finally { Free(ref sample); Free(ref buffer); }
        }

        public void Finish() => Must(Call<Bare>(writer, 11)(writer), "finish the video");

        public void Dispose()
        {
            Free(ref writer);
            if (started) { started = false; MFShutdown(); }
            if (ready) { ready = false; CoUninitialize(); }
        }
    }
}
