using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TouchpadControl;

/// <summary>
/// 把文本输出到标准输出（尽力而为，绝不阻塞主流程）。
///
/// 说明：GUI 程序默认没有控制台，但会继承启动它的终端/管道的标准句柄，
/// 直接写入即可（无需 AttachConsole —— AttachConsole 在管道环境可能阻塞）。
/// 写入放到后台线程：即使句柄异常导致写入阻塞，也不会影响进程退出，
/// 结果始终可以通过结果文件读取（info.txt / selftest.txt）。
/// </summary>
internal static class ConsoleHelper
{
    public static void Write(string text)
    {
        var thread = new Thread(() =>
        {
            try
            {
                IntPtr stdout = NativeMethods.GetStdHandle(-11); // STD_OUTPUT_HANDLE
                if (stdout == IntPtr.Zero || stdout == new IntPtr(-1))
                {
                    return;
                }

                using var stream = new FileStream(new SafeFileHandle(stdout, false), FileAccess.Write);
                using var writer = new StreamWriter(stream) { AutoFlush = true };
                writer.Write(text);
                writer.Flush();
            }
            catch
            {
                // 控制台输出失败不影响主功能
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
    }
}
