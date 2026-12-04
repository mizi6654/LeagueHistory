//using System.Diagnostics;
//using System.Runtime.InteropServices;

//namespace League.Services
//{
//    public class GameInputService
//    {
//        #region Win32 P/Invoke 定义 (保持不变)
//        [StructLayout(LayoutKind.Sequential)]
//        private struct INPUT
//        {
//            public uint type;
//            public InputUnion u;
//        }

//        [StructLayout(LayoutKind.Explicit)]
//        private struct InputUnion
//        {
//            [FieldOffset(0)] public MOUSEINPUT mi;
//            [FieldOffset(0)] public KEYBDINPUT ki;
//            [FieldOffset(0)] public HARDWAREINPUT hi;
//        }

//        [StructLayout(LayoutKind.Sequential)]
//        private struct KEYBDINPUT
//        {
//            public ushort wVk;
//            public ushort wScan;
//            public uint dwFlags;
//            public uint time;
//            public IntPtr dwExtraInfo;
//        }

//        [StructLayout(LayoutKind.Sequential)]
//        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
//        [StructLayout(LayoutKind.Sequential)] private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL; public ushort wParamH; }

//        [DllImport("user32.dll", SetLastError = true)]
//        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

//        private const uint INPUT_KEYBOARD = 1;
//        private const uint KEYEVENTF_KEYDOWN = 0x0000;
//        private const uint KEYEVENTF_KEYUP = 0x0002;
//        private const uint KEYEVENTF_UNICODE = 0x0004;
//        private const ushort VK_RETURN = 0x0D;
//        private const ushort SCAN_RETURN = 0x1C;

//        private readonly Random _random = new Random();
//        #endregion

//        /// <summary>
//        /// 游戏内秒级战绩发送（原子级瞬发版：全队发送仅需 3-4 秒）
//        /// </summary>
//        public async Task<bool> SendInGameMessageAsync(string message)
//        {
//            if (string.IsNullOrWhiteSpace(message)) return false;

//            try
//            {
//                string[] lines = message.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

//                foreach (var line in lines)
//                {
//                    // 1. 唤起聊天框 (压缩回车时间)
//                    SendHardwareKey(VK_RETURN, SCAN_RETURN, false);
//                    await Task.Delay(_random.Next(15, 25));
//                    SendHardwareKey(VK_RETURN, SCAN_RETURN, true);

//                    // 预留极短的 UI 响应时间（100ms 足够游戏内 UI 聚焦）
//                    await Task.Delay(_random.Next(80, 120));

//                    // 2. 核心优化：整行文本作为一个原子操作瞬间注入 (耗时 0ms)
//                    SendUnicodeStringInstant(line);

//                    // 预留极其短暂的字数缓冲区反应时间
//                    await Task.Delay(_random.Next(100, 150));

//                    // 3. 回车发送
//                    SendHardwareKey(VK_RETURN, SCAN_RETURN, false);
//                    await Task.Delay(_random.Next(15, 25));
//                    SendHardwareKey(VK_RETURN, SCAN_RETURN, true);

//                    // 行间延迟（防国服速度过快被屏蔽，留 500ms 足够安全）
//                    await Task.Delay(_random.Next(500, 700));
//                }

//                return true;
//            }
//            catch (Exception ex)
//            {
//                Debug.WriteLine($"[秒级输入失败]: {ex.Message}");
//                return false;
//            }
//        }

//        /// <summary>
//        /// 将整行字符串打包进同一个输入队列数组，实现不讲道理的瞬间粘贴效果
//        /// </summary>
//        private void SendUnicodeStringInstant(string text)
//        {
//            if (string.IsNullOrEmpty(text)) return;

//            int len = text.Length;
//            // 每个字符包含 按下 和 弹起 2个事件
//            INPUT[] inputs = new INPUT[len * 2];
//            int inputSize = Marshal.SizeOf(typeof(INPUT));

//            for (int i = 0; i < len; i++)
//            {
//                char c = text[i];

//                // 填充按下事件
//                inputs[i * 2] = new INPUT
//                {
//                    type = INPUT_KEYBOARD,
//                    u = new InputUnion
//                    {
//                        ki = new KEYBDINPUT
//                        {
//                            wVk = 0,
//                            wScan = c,
//                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYDOWN,
//                            time = 0,
//                            dwExtraInfo = IntPtr.Zero
//                        }
//                    }
//                };

//                // 填充弹起事件
//                inputs[i * 2 + 1] = new INPUT
//                {
//                    type = INPUT_KEYBOARD,
//                    u = new InputUnion
//                    {
//                        ki = new KEYBDINPUT
//                        {
//                            wVk = 0,
//                            wScan = c,
//                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
//                            time = 0,
//                            dwExtraInfo = IntPtr.Zero
//                        }
//                    }
//                };
//            }

//            // 一条系统指令将整个数组全部发送出去，底层多线程原子化执行
//            SendInput((uint)inputs.Length, inputs, inputSize);
//        }

//        private void SendHardwareKey(ushort vk, ushort scan, bool isKeyUp)
//        {
//            INPUT[] inputs = new INPUT[1];
//            inputs[0] = new INPUT
//            {
//                type = INPUT_KEYBOARD,
//                u = new InputUnion
//                {
//                    ki = new KEYBDINPUT
//                    {
//                        wVk = vk,
//                        wScan = scan,
//                        dwFlags = isKeyUp ? KEYEVENTF_KEYUP : KEYEVENTF_KEYDOWN,
//                        time = 0,
//                        dwExtraInfo = IntPtr.Zero
//                    }
//                }
//            };
//            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
//        }
//    }
//}

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace League.Services
{
    public class GameInputService
    {
        #region Win32

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx; public int dy; public uint mouseData;
            public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg; public ushort wParamL; public ushort wParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYDOWN = 0x0000;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_RETURN = 0x0D;
        private const ushort SCAN_RETURN = 0x1C;
        private const int SW_RESTORE = 9;

        private readonly Random _random = new Random();

        // 可按机器手感微调（单位 ms）
        private const int OpenChatWaitMin = 150;    // 150/220  默认120
        private const int OpenChatWaitMax = 180;
        private const int AfterTypeWaitMin = 120;
        private const int AfterTypeWaitMax = 250;
        private const int BetweenLinesMin = 500;    // 500/650  默认420
        private const int BetweenLinesMax = 550;

        #endregion

        /// <summary>
        /// 游戏内发送：只按一次 Enter 打开，避免双回车关窗吞字
        /// </summary>
        //public async Task<bool> SendInGameMessageAsync(string message)
        //{
        //    if (string.IsNullOrWhiteSpace(message)) return false;

        //    try
        //    {
        //        EnsureGameWindowForeground();

        //        string[] lines = message.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        //        if (lines.Length == 0) return false;

        //        for (int i = 0; i < lines.Length; i++)
        //        {
        //            string line = lines[i].Trim();
        //            if (string.IsNullOrEmpty(line)) continue;

        //            // 游戏内单条过长容易被截断/丢弃，可选保护（约 120 汉字较稳，可按需改）
        //            //if (line.Length > 120)
        //            //    line = line.Substring(0, 120);

        //            // 1. 只按一次 Enter 打开聊天（不要连按两次）
        //            await PressEnterAsync();
        //            await Task.Delay(_random.Next(OpenChatWaitMin, OpenChatWaitMax));

        //            // 2. 注入整行
        //            SendUnicodeStringInstant(line);

        //            // 3. 稍等再发送
        //            await Task.Delay(_random.Next(AfterTypeWaitMin, AfterTypeWaitMax));

        //            // 4. Enter 发送
        //            await PressEnterAsync();

        //            // 5. 行间间隔（最后一行可略短）
        //            if (i < lines.Length - 1)
        //                await Task.Delay(_random.Next(BetweenLinesMin, BetweenLinesMax));
        //        }

        //        return true;
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"[秒级输入失败]: {ex.Message}");
        //        return false;
        //    }
        //}

        /// <summary>
        /// 游戏内发送：只按一次 Enter 打开；超长行按游戏上限拆成多条再发
        /// </summary>
        public async Task<bool> SendInGameMessageAsync(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;

            try
            {
                EnsureGameWindowForeground();

                string[] rawLines = message.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (rawLines.Length == 0) return false;

                const int maxLen = 75;
                var lines = new List<string>();
                foreach (var raw in rawLines)
                {
                    foreach (var chunk in ChunkLine(raw, maxLen))
                        lines.Add(chunk);
                }

                if (lines.Count == 0) return false;

                Debug.WriteLine($"[GameInput] ========== 开始发送 共 {lines.Count} 段 ==========");
                for (int k = 0; k < lines.Count; k++)
                    Debug.WriteLine($"[GameInput] 段[{k + 1}/{lines.Count}] 字数={lines[k].Length} 内容=【{lines[k]}】");

                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;

                    Debug.WriteLine($"[GameInput] >>> 第 {i + 1}/{lines.Count} 段 开始 | 字数={line.Length}");
                    Debug.WriteLine($"[GameInput] >>> 完整内容: 【{line}】");

                    // 1. 打开聊天
                    await PressEnterAsync();
                    Debug.WriteLine($"[GameInput]     已按 Enter 打开聊天");
                    await Task.Delay(_random.Next(OpenChatWaitMin, OpenChatWaitMax));

                    // 2. 注入
                    SendUnicodeStringInstant(line);
                    Debug.WriteLine($"[GameInput]     已注入 Unicode，字数={line.Length}");

                    // 3. 等待
                    await Task.Delay(_random.Next(AfterTypeWaitMin, AfterTypeWaitMax));

                    // 4. 发送
                    await PressEnterAsync();
                    Debug.WriteLine($"[GameInput]     已按 Enter 发送");

                    // 5. 行间间隔
                    if (i < lines.Count - 1)
                    {
                        int gap = _random.Next(BetweenLinesMin, BetweenLinesMax);
                        Debug.WriteLine($"[GameInput]     等待下一段 {gap}ms");
                        await Task.Delay(gap);
                    }
                }

                Debug.WriteLine($"[GameInput] ========== 全部 {lines.Count} 段已按键完毕 ==========");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[秒级输入失败]: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 将单行按 maxLen 切段，避免被游戏内聊天字数限制截断
        /// </summary>
        private static IEnumerable<string> ChunkLine(string line, int maxLen = 70)
        {
            if (string.IsNullOrWhiteSpace(line))
                yield break;

            line = line.Trim();
            while (line.Length > maxLen)
            {
                int cut = maxLen;
                // 在后半段里找标点，尽量不拆开词语
                for (int i = maxLen; i >= maxLen * 2 / 3; i--)
                {
                    char c = line[i - 1];
                    if (c is '，' or '。' or '；' or '！' or '？' or ',' or '.' or ' ' or '：' or ':')
                    {
                        cut = i;
                        break;
                    }
                }

                yield return line.Substring(0, cut).TrimEnd();
                line = line.Substring(cut).TrimStart();
            }

            if (line.Length > 0)
                yield return line;
        }

        private async Task PressEnterAsync()
        {
            SendHardwareKey(VK_RETURN, SCAN_RETURN, false);
            await Task.Delay(_random.Next(18, 30));
            SendHardwareKey(VK_RETURN, SCAN_RETURN, true);
        }

        private void EnsureGameWindowForeground()
        {
            try
            {
                IntPtr gameHwnd = IntPtr.Zero;

                EnumWindows((hWnd, _) =>
                {
                    GetWindowThreadProcessId(hWnd, out uint pid);
                    try
                    {
                        var proc = Process.GetProcessById((int)pid);
                        string name = proc.ProcessName ?? "";
                        if (name.Equals("League of Legends", StringComparison.OrdinalIgnoreCase))
                        {
                            gameHwnd = hWnd;
                            return false;
                        }
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);

                if (gameHwnd != IntPtr.Zero)
                {
                    ShowWindow(gameHwnd, SW_RESTORE);
                    SetForegroundWindow(gameHwnd);
                    // 只短暂等一下切前台，不要 Sleep 太久
                    Thread.Sleep(40);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GameInput] 置前窗口异常: {ex.Message}");
            }
        }

        private void SendUnicodeStringInstant(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            int len = text.Length;
            INPUT[] inputs = new INPUT[len * 2];
            int inputSize = Marshal.SizeOf(typeof(INPUT));

            for (int i = 0; i < len; i++)
            {
                char c = text[i];

                inputs[i * 2] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = c,
                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYDOWN,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };

                inputs[i * 2 + 1] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = c,
                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };
            }

            SendInput((uint)inputs.Length, inputs, inputSize);
        }

        private void SendHardwareKey(ushort vk, ushort scan, bool isKeyUp)
        {
            INPUT[] inputs =
            {
                new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = vk,
                            wScan = scan,
                            dwFlags = isKeyUp ? KEYEVENTF_KEYUP : KEYEVENTF_KEYDOWN,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}