using System;
using System.Runtime.InteropServices;

namespace CommandVerifier
{
    /// <summary>
    /// Minimal Core Audio master-volume reader. Only IMMDeviceEnumerator, IMMDevice and
    /// IAudioEndpointVolume are declared, and only the getter is used.
    /// </summary>
    internal static class CoreAudio
    {
        private static readonly Guid ClsidMmDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IidMmDeviceEnumerator = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        private static readonly Guid IidAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            int GetDevice(string id, out IMMDevice device);
            int RegisterEndpointNotificationCallback(IntPtr client);
            int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            int OpenPropertyStore(int access, out IntPtr properties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            int GetState(out int state);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr notify);
            int UnregisterControlChangeNotify(IntPtr notify);
            int GetChannelCount(out int count);
            int SetMasterVolumeLevel(float level, Guid context);
            int SetMasterVolumeLevelScalar(float level, Guid context);
            int GetMasterVolumeLevel(out float level);
            int GetMasterVolumeLevelScalar(out float level);
        }

        private const int ERender = 0;
        private const int EMultimedia = 1;

        public static float GetMasterVolume()
        {
            object enumeratorObject = Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator));
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)enumeratorObject;
            IMMDevice device;
            int hr = enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out device);
            if (hr != 0) throw new COMException("no default render endpoint", hr);

            Guid iid = IidAudioEndpointVolume;
            object volumeObject;
            hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out volumeObject);
            if (hr != 0) throw new COMException("IAudioEndpointVolume activation failed", hr);

            IAudioEndpointVolume volume = (IAudioEndpointVolume)volumeObject;
            float scalar;
            hr = volume.GetMasterVolumeLevelScalar(out scalar);
            if (hr != 0) throw new COMException("GetMasterVolumeLevelScalar failed", hr);
            return scalar;
        }
    }
}
