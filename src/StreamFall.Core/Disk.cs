using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace StreamFall.Core;

/// <summary>경로가 있는 드라이브의 종류를 알아낸다.</summary>
static class Disk
{
    static string Root(string path) => Path.GetPathRoot(Path.GetFullPath(path))!;

    public static bool IsRemote(string path)
    {
        var root = Root(path);
        return root.StartsWith(@"\\") || new DriveInfo(root).DriveType == DriveType.Network;
    }

    public static bool Same(string a, string b) => string.Equals(Root(a), Root(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>헤드가 움직이는 하드디스크인가. 네트워크이거나 알아낼 수 없으면 false. 관리자 권한은 필요 없다.</summary>
    // shortcut: 드라이브 문자로만 묻는다. 폴더에 연결한 디스크도 구분해야 하면 GetVolumePathName을 쓴다.
    public static bool IsHardDisk(string path)
    {
        using var volume = CreateFile(@"\\.\" + Root(path).TrimEnd('\\'), 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
        if (volume.IsInvalid) return false;
        int[] query = [7, 0, 0]; // STORAGE_PROPERTY_QUERY: StorageDeviceSeekPenaltyProperty
        var answer = new byte[12]; // DEVICE_SEEK_PENALTY_DESCRIPTOR: 버전 4바이트, 크기 4바이트, 헤드 이동 여부 1바이트
        const uint queryProperty = 0x2D1400; // IOCTL_STORAGE_QUERY_PROPERTY
        return DeviceIoControl(volume, queryProperty, query, 12, answer, answer.Length, out var got, 0) && got >= 9 && answer[8] != 0;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [DllImport("kernel32.dll")]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, int[] input, int inputSize, byte[] output, int outputSize, out int returned, nint overlapped);
}
