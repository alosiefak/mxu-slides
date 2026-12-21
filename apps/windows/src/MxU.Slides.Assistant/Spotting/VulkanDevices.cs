using System.Runtime.InteropServices;
using System.Text;

namespace MxU.Slides.Assistant.Spotting;

/// <summary>
/// The graphics cards Vulkan can see, in Vulkan's own order, so Whisper can be put on the right one.
/// <para>
/// A laptop like the church's has two: the processor's own (Intel UHD) and the real one (GTX 1650).
/// whisper.cpp's Vulkan build takes the first it's given, which there is the Intel one, and on it
/// Whisper is slower than on the processor (measured: 0.62 s of work a second of speech, against
/// 0.53 on the processor and 0.11 on the GTX 1650). So the worker asks Vulkan for the list and
/// tells whisper.cpp to use a dedicated card when there is one
/// (<c>GGML_VK_VISIBLE_DEVICES</c>, which counts in this order).
/// </para>
/// Plain calls into Windows' Vulkan loader (vulkan-1.dll, installed with any recent graphics
/// driver). Without it, or with no card, the list is empty and Whisper stays on the processor.
/// </summary>
public static class VulkanDevices
{
    /// <summary>A card: its place in Vulkan's list, its name, and whether it is a dedicated one.</summary>
    public sealed record Device(int Index, string Name, bool Dedicated);

    /// <summary>The cards, in Vulkan's order (empty when Vulkan isn't there).</summary>
    public static IReadOnlyList<Device> List()
    {
        try
        {
            return Enumerate();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or SEHException)
        {
            return [];
        }
    }

    /// <summary>The card Whisper should use: the first dedicated one, else none (the processor is then better).</summary>
    public static Device? Best(IReadOnlyList<Device> devices) => devices.FirstOrDefault(d => d.Dedicated);

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public int SType; // 1: VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO
        public IntPtr Next;
        public uint Flags;
        public IntPtr ApplicationInfo;
        public uint EnabledLayerCount;
        public IntPtr EnabledLayerNames;
        public uint EnabledExtensionCount;
        public IntPtr EnabledExtensionNames;
    }

    [DllImport("vulkan-1.dll")]
    private static extern int vkCreateInstance(ref InstanceCreateInfo info, IntPtr allocator, out IntPtr instance);

    [DllImport("vulkan-1.dll")]
    private static extern void vkDestroyInstance(IntPtr instance, IntPtr allocator);

    [DllImport("vulkan-1.dll")]
    private static extern int vkEnumeratePhysicalDevices(IntPtr instance, ref uint count, IntPtr[]? devices);

    [DllImport("vulkan-1.dll")]
    private static extern void vkGetPhysicalDeviceProperties(IntPtr device, IntPtr properties);

    private static List<Device> Enumerate()
    {
        var info = new InstanceCreateInfo { SType = 1 };
        if (vkCreateInstance(ref info, IntPtr.Zero, out var instance) != 0 || instance == IntPtr.Zero) return [];
        try
        {
            uint count = 0;
            if (vkEnumeratePhysicalDevices(instance, ref count, null) != 0 || count == 0) return [];
            var handles = new IntPtr[count];
            if (vkEnumeratePhysicalDevices(instance, ref count, handles) is not (0 or 5)) return []; // 5: VK_INCOMPLETE
            var found = new List<Device>();
            // VkPhysicalDeviceProperties is 824 bytes; its type is at 16 and its name (256 bytes) at 20.
            var properties = Marshal.AllocHGlobal(4096);
            try
            {
                for (var i = 0; i < count; i++)
                {
                    vkGetPhysicalDeviceProperties(handles[i], properties);
                    var type = Marshal.ReadInt32(properties, 16);
                    var name = new byte[256];
                    Marshal.Copy(properties + 20, name, 0, name.Length);
                    var end = Array.IndexOf(name, (byte)0);
                    found.Add(new Device(i, Encoding.UTF8.GetString(name, 0, end < 0 ? name.Length : end), type == 2)); // 2: VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU
                }
            }
            finally
            {
                Marshal.FreeHGlobal(properties);
            }
            return found;
        }
        finally
        {
            vkDestroyInstance(instance, IntPtr.Zero);
        }
    }
}
