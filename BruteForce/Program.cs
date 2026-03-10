using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

class Program
{
    // ===============================================
    //  АЛФАВИТЫ (HYBRID v7.0 + v6.0)
    // ===============================================
    static readonly byte[] ASCII =
        Encoding.Latin1.GetBytes(
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%^&*()_+-=[]{}|;:,.<>?");

    static readonly byte[] WIN =
        Encoding.Latin1.GetBytes(
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 !@#$%^&*()-_=+[]{}|;:',.<>?/");

    // Расширенный набор символов из версии v6.0
    static readonly byte[] EXTRA =
        Encoding.Latin1.GetBytes(
        "~`^°±§¶©®™µ¿¡«»¦¬¯²³¹¼½¾×÷ßàáâãäåæçèéêëìíîïðñòóôõöùúûüýþÿ");

    // ===============================================
    //  СОСТОЯНИЕ
    // ===============================================
    static volatile int  Found    = 0;
    static string        Target   = "";
    static byte[]        TargetB  = Array.Empty<byte>();
    static long          Attempts = 0;
    static volatile string CurTry = "";

    // ===============================================
    //  WINAPI
    // ===============================================
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LogonUser(string u, string d, string p, int lt, int lp, out IntPtr t);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    // ===============================================
    //  MAIN
    // ===============================================
    static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.CursorVisible  = false;

        while (true)
        {
            Console.Clear();
            Banner();
            int m = ShowMenu();
            if (m == 0) break;
            if (m == 4) { StrengthTest(); continue; }

            Found    = 0;
            Attempts = 0;
            CurTry   = "";
            Target   = "";
            TargetB  = Array.Empty<byte>();

            Console.Clear();
            Banner();
            RunBrute(m);

            Console.CursorVisible = true;
            C(ConsoleColor.DarkGray);
            Console.Write("\n  [Enter] --- вернуться в меню");
            R();
            Console.ReadLine();
        }

        Console.CursorVisible = true;
        Console.Clear();
    }

    // ===============================================
    //  МЕНЮ
    // ===============================================
    static int ShowMenu()
    {
        Console.WriteLine();
        string simd = Avx2.IsSupported ? "AVX2" : Sse2.IsSupported ? "SSE2" : "scalar";
        C(ConsoleColor.Green);
        Console.WriteLine($"  [ENGINE] C# unsafe + {simd} + stackalloc  |  Потоков: {Environment.ProcessorCount}");
        R(); Console.WriteLine();
        MenuItem('1', "[1] Быстрый перебор",           "ASCII + доп.символы, до 6 симв.",    ConsoleColor.Cyan);
        MenuItem('2', "[2] Длинный пароль",             "ASCII, до 12 симв.",                  ConsoleColor.Yellow);
        MenuItem('3', "[3] Пароль Windows (WinLogon)",  "реальная проверка через WinAPI",      ConsoleColor.Red);
        MenuItem('4', "[4] Тест стойкости пароля",      "за сколько времени взломают?",        ConsoleColor.Magenta);
        MenuItem('0', "[0] Выход",                      "",                                    ConsoleColor.DarkGray);

        C(ConsoleColor.DarkGray); Console.Write("\n  Выбор: "); R();
        while (true)
        {
            char k = Console.ReadKey(true).KeyChar;
            if (k >= '0' && k <= '4') { Console.WriteLine(k); return k - '0'; }
        }
    }

    static void MenuItem(char key, string title, string desc, ConsoleColor col)
    {
        C(col);   Console.Write($"  {title}");
        C(ConsoleColor.DarkGray);
        if (desc != "") Console.Write($"  ---  {desc}");
        Console.WriteLine(); R();
    }

    // ===============================================
    //  ЗАПУСК БРУТФОРСА
    // ===============================================
    static void RunBrute(int mode)
    {
        string user = "";
        Console.CursorVisible = true;

        if (mode == 3)
        {
            C(ConsoleColor.Yellow); Console.Write("\n  Пользователь Windows: "); R();
            user = Console.ReadLine() ?? "";
        }
        else
        {
            C(ConsoleColor.Yellow); Console.Write("\n  Введите тестовый пароль: "); R();
            Target = Console.ReadLine() ?? "";
            TargetB = Encoding.Latin1.GetBytes(Target);
        }

        Console.CursorVisible = false;

        bool   useExtra = mode == 1;
        int    maxLen   = mode == 2 ? 12 : mode == 3 ? 10 : 6;
        byte[] alpha    = mode == 3 ? WIN : ASCII;

        // Объединяем алфавиты если нужно
        byte[] fullAlpha = alpha;
        if (useExtra)
        {
            fullAlpha = new byte[alpha.Length + EXTRA.Length];
            Array.Copy(alpha, fullAlpha, alpha.Length);
            Array.Copy(EXTRA, 0, fullAlpha, alpha.Length, EXTRA.Length);
        }

        Console.WriteLine();
        C(ConsoleColor.DarkGray);
        Console.WriteLine($"  Алфавит : {fullAlpha.Length} симв. | Макс.дл.: {maxLen} | Потоков: {Environment.ProcessorCount}");
        R(); Console.WriteLine();

        int uiTop = Console.CursorTop;
        for(int i=0;i<4;i++) Console.WriteLine(new string(' ',78));
        Console.WriteLine();
        int resultLine = Console.CursorTop;

        var sw = Stopwatch.StartNew();
        StartStats(sw, uiTop);

        if (mode == 3) BruteWin(user, fullAlpha, maxLen, uiTop);
        else           BruteUnsafe(fullAlpha, maxLen, uiTop);

        sw.Stop();
        Interlocked.Exchange(ref Found, 1);
        Thread.Sleep(150);

        Console.SetCursorPosition(0, resultLine);
        for(int i=0;i<5;i++) Console.WriteLine(new string(' ',78));
        Console.SetCursorPosition(0, resultLine);

        bool didFind = Found == 1 && (Target.Length > 0 || mode == 3);
        if (didFind)
        {
            string pwd = mode == 3 ? CurTry : Target;
            C(ConsoleColor.Green);
            Console.WriteLine($"  +--------------------------------------+");
            Console.WriteLine($"  |  >> ПАРОЛЬ НАЙДЕН: {pwd,-18} |");
            Console.WriteLine($"  +--------------------------------------+");
        }
        else
        {
            C(ConsoleColor.Red);
            Console.WriteLine("  >> Пароль не найден в заданном диапазоне.");
        }
        R();
        C(ConsoleColor.DarkGray);
        Console.WriteLine($"\n  Время: {sw.Elapsed.TotalSeconds:F3}s  |  Попыток: {Attempts:N0}");
        R();
    }

    // ===============================================
    //  ПОТОК СТАТИСТИКИ
    // ===============================================
    static void StartStats(Stopwatch sw, int uiTop)
    {
        new Thread(() =>
        {
            long prev = 0;
            while (Found == 0)
            {
                Thread.Sleep(100);
                long   cur = Interlocked.Read(ref Attempts);
                double rps = (cur - prev) / 0.1 / 1_000_000.0;
                prev = cur;
                double el = sw.Elapsed.TotalSeconds;
                string ct = CurTry;
                int    bar = Math.Min((int)(el % 30 / 30.0 * 26), 26);

                int savedTop  = Console.CursorTop;
                int savedLeft = Console.CursorLeft;
                Console.CursorVisible = false;

                WriteAt(uiTop + 0,
                    ConsoleColor.DarkYellow, "  Сейчас : ",
                    ConsoleColor.White,       (ct.Length > 52 ? ct[..52] : ct).PadRight(54) + "  ");

                WriteAt(uiTop + 1,
                    ConsoleColor.Green,      $"  {rps,9:F2}M/сек",
                    ConsoleColor.DarkGray,   $"   |  Всего: ",
                    ConsoleColor.Cyan,       $"{cur / 1_000_000.0,10:F1}M   ");

                WriteAt(uiTop + 2,
                    ConsoleColor.DarkGray,   $"  Время  : {el,8:F2}s  [",
                    ConsoleColor.Magenta,     new string('#', bar) + new string('.', 26 - bar),
                    ConsoleColor.DarkGray,   "]   ");

                Console.SetCursorPosition(savedLeft, savedTop);
            }
        }) { IsBackground = true }.Start();
    }

    // ════════════════════════════════════════════════════════
    //  ГЛАВНОЕ ЯДРО: unsafe + stackalloc + SIMD сравнение
    //  Каждый поток работает со своим стеком, ноль heap аллокаций
    // ════════════════════════════════════════════════════════
    static unsafe void BruteUnsafe(byte[] alpha, int maxLen, int uiTop)
    {
        int alphaLen = alpha.Length;

        fixed (byte* pAlpha  = alpha)
        fixed (byte* pTarget = TargetB)
        {
            int tLen = TargetB.Length;
            
            // Копируем указатели в переменные для использования в Parallel.For
            byte* alphaPtr = pAlpha;
            byte* targetPtr = pTarget;

            for (int len = 1; len <= maxLen && Found == 0; len++)
            {
                int L = len;
                WriteAt(uiTop + 3, ConsoleColor.DarkCyan,
                    $"  Длина: {len} из {maxLen} [{(Avx2.IsSupported ? "AVX2" : Sse2.IsSupported ? "SSE2" : "scalar")}]                    ");

                Parallel.For(0, alphaLen,
                    new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                    fi =>
                    {
                        if (Found != 0) return;

                        // ── Весь рабочий буфер на стеке ──────────────
                        byte* buf     = stackalloc byte[32]; // пароль
                        int*  indices = stackalloc int[16];  // индексы

                        // Инициализация
                        buf[0] = alphaPtr[fi];
                        for (int i = 1; i < L; i++) { indices[i] = 0; buf[i] = alphaPtr[0]; }
                        buf[L] = 0;

                        long localCnt = 0;

                        while (Found == 0)
                        {
                            localCnt++;

                            // Обновляем UI редко — не тратим время
                            if ((localCnt & 0x7FFFF) == 0)
                            {
                                Interlocked.Add(ref Attempts, 0x80000);
                                localCnt = 0;
                                CurTry = new string((sbyte*)buf, 0, L, Encoding.Latin1);
                            }

                            // ── СРАВНЕНИЕ: SIMD если доступно ────────
                            if (L == tLen && SimdEquals(buf, targetPtr, L))
                            {
                                CurTry = new string((sbyte*)buf, 0, L, Encoding.Latin1);
                                Interlocked.Exchange(ref Found, 1);
                                Interlocked.Add(ref Attempts, localCnt);
                                return;
                            }

                            // ── ИНКРЕМЕНТ индексов ────────────────────
                            int pos = L - 1;
                            while (pos >= 1)
                            {
                                if (++indices[pos] < alphaLen)
                                {
                                    buf[pos] = alphaPtr[indices[pos]];
                                    // Сбрасываем всё после pos
                                    for (int j = pos + 1; j < L; j++) { indices[j] = 0; buf[j] = alphaPtr[0]; }
                                    goto next;
                                }
                                indices[pos] = 0;
                                buf[pos]     = alphaPtr[0];
                                pos--;
                            }
                            // Исчерпали все комбинации для этого fi
                            Interlocked.Add(ref Attempts, localCnt);
                            return;
                            next:;
                        }
                        Interlocked.Add(ref Attempts, localCnt);
                    });
            }
        }
    }

    // ── SIMD сравнение байтовых буферов ──────────────────────
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static unsafe bool SimdEquals(byte* a, byte* b, int len)
    {
        int i = 0;

        // AVX2: сравниваем 32 байта за раз
        if (Avx2.IsSupported && len >= 32)
        {
            for (; i + 32 <= len; i += 32)
            {
                var va = Avx.LoadVector256(a + i);
                var vb = Avx.LoadVector256(b + i);
                var cmp = Avx2.CompareEqual(va, vb);
                if (Avx2.MoveMask(cmp) != unchecked((int)0xFFFFFFFF)) return false;
            }
        }

        // SSE2: сравниваем 16 байт за раз
        if (Sse2.IsSupported && i + 16 <= len)
        {
            for (; i + 16 <= len; i += 16)
            {
                var va  = Sse2.LoadVector128(a + i);
                var vb  = Sse2.LoadVector128(b + i);
                var cmp = Sse2.CompareEqual(va, vb);
                if (Sse2.MoveMask(cmp) != 0xFFFF) return false;
            }
        }

        // Остаток — uint64 блоками
        for (; i + 8 <= len; i += 8)
            if (*(ulong*)(a + i) != *(ulong*)(b + i)) return false;

        for (; i + 4 <= len; i += 4)
            if (*(uint*)(a + i) != *(uint*)(b + i)) return false;

        // Хвост побайтно
        for (; i < len; i++)
            if (a[i] != b[i]) return false;

        return true;
    }

    // ════════════════════════════════════════════════════════
    //  WINDOWS LOGON
    // ════════════════════════════════════════════════════════
    static void BruteWin(string user, byte[] alpha, int maxLen, int uiTop)
    {
        WriteAt(uiTop + 3, ConsoleColor.Red, "  >> WinLogon: нужны права Администратора!          ");
        Thread.Sleep(1000);
        string domain = Environment.MachineName;
        for (int len = 1; len <= maxLen && Found == 0; len++)
        {
            int L = len;
            WriteAt(uiTop + 3, ConsoleColor.DarkCyan, $"  Длина: {len} из {maxLen} [WinLogon]                    ");
            Parallel.For(0, alpha.Length,
                new ParallelOptions { MaxDegreeOfParallelism = 4 },
                () => new char[L],
                (fi, state, buf) =>
                {
                    if (Found != 0) { state.Stop(); return buf; }
                    buf[0] = (char)alpha[fi];
                    WinInner(buf, 1, L, alpha, user, domain);
                    return buf;
                }, _ => { });
        }
    }

    static void WinInner(char[] buf, int pos, int len, byte[] alpha, string user, string domain)
    {
        if (Found != 0) return;
        if (pos == len)
        {
            Interlocked.Increment(ref Attempts);
            string pwd = new string(buf);
            CurTry = pwd;
            if (LogonUser(user, domain, pwd, 2, 0, out IntPtr tok))
            {
                CloseHandle(tok);
                Interlocked.Exchange(ref Found, 1);
                CurTry = pwd;
                Target = pwd;
            }
            return;
        }
        for (int i = 0; i < alpha.Length; i++)
        {
            if (Found != 0) return;
            buf[pos] = (char)alpha[i];
            WinInner(buf, pos + 1, len, alpha, user, domain);
        }
    }

    // ===============================================
    //  РЕЖИМ 4 - ТЕСТ СТОЙКОСТИ ПАРОЛЯ
    // ===============================================
    static void StrengthTest()
    {
        Console.Clear();
        Banner();
        C(ConsoleColor.Magenta);
        Console.WriteLine("\n  +======================================+");
        Console.WriteLine("  |     ТЕСТ СТОЙКОСТИ ПАРОЛЯ           |");
        Console.WriteLine("  +======================================+\n");
        R();
        C(ConsoleColor.Yellow); Console.Write("  Введите пароль (скрыто): "); R();

        Console.CursorVisible = true;
        var sb = new StringBuilder();
        ConsoleKeyInfo k;
        while ((k = Console.ReadKey(true)).Key != ConsoleKey.Enter)
        {
            if (k.Key == ConsoleKey.Backspace && sb.Length > 0)
            { sb.Remove(sb.Length - 1, 1); Console.Write("\b \b"); }
            else if (k.Key != ConsoleKey.Backspace && k.KeyChar >= 32)
            { sb.Append(k.KeyChar); Console.Write('*'); }
        }
        Console.CursorVisible = false;
        Console.WriteLine("\n");
        Analyze(sb.ToString());

        C(ConsoleColor.DarkGray); Console.Write("\n  [Enter] --- назад..."); R();
        Console.ReadLine();
    }

    static void Analyze(string pwd)
    {
        if (string.IsNullOrEmpty(pwd)) { C(ConsoleColor.Red); Console.WriteLine("  >> Пароль пустой!"); R(); return; }
        bool lo = false, hi = false, dig = false, sp = false, ext = false;
        int rep = 0; bool seq = false;
        for (int i = 0; i < pwd.Length; i++)
        {
            char ch = pwd[i];
            if (char.IsLower(ch)) lo = true; else if (char.IsUpper(ch)) hi = true;
            else if (char.IsDigit(ch)) dig = true; else if (ch > 127) ext = true; else sp = true;
            if (i > 0 && pwd[i] == pwd[i - 1]) rep++;
            if (i > 0 && Math.Abs(pwd[i] - pwd[i - 1]) == 1) seq = true;
        }
        string l = pwd.ToLower();
        bool isC = l.Contains("password") || l.Contains("пароль") || l.Contains("qwerty") ||
                   l.Contains("123456") || l.Contains("admin") || l.Contains("letmein") ||
                   l.Contains("welcome") || l.Contains("monkey") || l.Contains("dragon") || l.Contains("master");
        long aS = 0;
        if (lo) aS += 26; if (hi) aS += 26; if (dig) aS += 10; if (sp) aS += 32; if (ext) aS += 100;
        if (aS == 0) aS = 26;
        int L = pwd.Length;
        double comb = Math.Pow(aS, L);
        double pen = 1.0;
        if (isC) pen *= 0.001; if (rep > 2) pen *= 0.5; if (seq) pen *= 0.7;
        double sB = comb / 2 / 5e8 * pen, sG = comb / 2 / 1e11 * pen, sO = comb / 2 / 10 * pen;
        double ent = L * Math.Log2(aS); if (isC) ent = Math.Min(ent, 10);

        C(ConsoleColor.DarkGray);
        Console.WriteLine("  +---------------------------------------------------+");
        Console.WriteLine($"  |  Длина    : {L,-38}|");
        Console.WriteLine($"  |  Алфавит  : {aS,-38}|");
        Console.WriteLine($"  |  Энтропия : {ent:F1} бит{"",-33}|");
        Console.WriteLine($"  |  Комбинаций: {FmtBig(comb),-37}|");
        Console.WriteLine("  +---------------------------------------------------+\n");
        R();
        Console.Write("  Символы: ");
        Bdg(lo, "a-z", ConsoleColor.Cyan); Bdg(hi, "A-Z", ConsoleColor.Yellow);
        Bdg(dig, "0-9", ConsoleColor.Green); Bdg(sp, "!@#", ConsoleColor.Magenta);
        Bdg(ext, "ext", ConsoleColor.DarkYellow);
        Console.WriteLine("\n");
        if (isC) { C(ConsoleColor.Red); Console.WriteLine("  !! СЛОВАРНЫЙ ПАРОЛЬ!"); R(); Console.WriteLine(); }
        if (rep > 2) { C(ConsoleColor.DarkYellow); Console.WriteLine("  !! Много повторов"); R(); }
        if (seq) { C(ConsoleColor.DarkYellow); Console.WriteLine("  !! Последовательности (abc, 123...)"); R(); }
        int bars = Math.Min((int)(ent / 2.5), 32);
        ConsoleColor bc = ent < 28 ? ConsoleColor.Red : ent < 40 ? ConsoleColor.Yellow : ent < 60 ? ConsoleColor.Cyan : ConsoleColor.Green;
        C(ConsoleColor.DarkGray); Console.Write("  Энтропия : [");
        C(bc); Console.Write(new string('#', bars) + new string('.', 32 - bars));
        C(ConsoleColor.DarkGray); Console.WriteLine($"]  {ent:F0} бит\n"); R();
        C(ConsoleColor.DarkGray);
        Console.WriteLine("  +--------------------------------------------+----------+");
        Console.WriteLine("  |  Метод атаки                               | Время    |");
        Console.WriteLine("  +--------------------------------------------+----------+");
        R();
        TR("  Наш брутфорс (C# unsafe+SIMD, ~500M/сек)", sB, GC(sB));
        TR("  GPU hashcat MD5 (100B/сек)", sG, GC(sG));
        TR("  Онлайн с rate-limit (10/сек)", sO, GC(sO));
        C(ConsoleColor.DarkGray); Console.WriteLine("  +--------------------------------------------+----------+"); R();
        Console.WriteLine();
        var (label, col) = GR(ent, isC);
        C(col); Console.WriteLine($"  Оценка: {label}"); R(); Console.WriteLine();
        C(ConsoleColor.DarkGray);
        if (L < 8) Tip("!!", "Слишком короткий - нужно минимум 12 символов");
        if (!hi) Tip(">>", "Добавьте заглавные буквы (A-Z)");
        if (!dig) Tip(">>", "Добавьте цифры (0-9)");
        if (!sp) Tip(">>", "Спецсимволы (!@#...) сильно увеличат стойкость");
        if (isC) Tip("!!", "Никогда не используйте словарные слова");
        if (ent > 60) Tip("OK", "Отличный пароль!");
        R();
    }

    static void TR(string label, double sec, ConsoleColor col)
    { C(ConsoleColor.DarkGray); Console.Write($"  | {label,-42} | "); C(col); Console.Write(FT(sec).PadRight(8)); C(ConsoleColor.DarkGray); Console.WriteLine(" |"); R(); }

    static ConsoleColor GC(double s) => s < 60 ? ConsoleColor.Red : s < 3600 ? ConsoleColor.DarkYellow : s < 86400 ? ConsoleColor.Yellow : s < 31_536_000 ? ConsoleColor.Cyan : ConsoleColor.Green;

    static (string, ConsoleColor) GR(double e, bool isC) =>
        isC ? ("КРИТИЧЕСКИ СЛАБЫЙ — словарный", ConsoleColor.Red) :
        e < 28 ? ("ОЧЕНЬ СЛАБЫЙ", ConsoleColor.Red) :
        e < 36 ? ("СЛАБЫЙ", ConsoleColor.DarkYellow) :
        e < 50 ? ("СРЕДНИЙ", ConsoleColor.Yellow) :
        e < 65 ? ("ХОРОШИЙ — годы на GPU", ConsoleColor.Cyan) :
        e < 80 ? ("СИЛЬНЫЙ — тысячи лет", ConsoleColor.Green) :
                 ("ОЧЕНЬ СИЛЬНЫЙ — практически вечно", ConsoleColor.Magenta);

    static string FT(double s) => s switch { < 0.001 => "<1мс", < 1 => $"{s * 1000:F0}мс", < 60 => $"{s:F0}с", < 3600 => $"{s / 60:F0}м", < 86400 => $"{s / 3600:F1}ч", < 2_592_000 => $"{s / 86400:F0}д", < 31_536_000 => $"{s / 2_592_000:F0}мес", < 3.15e9 => $"{s / 31_536_000:F0}лет", < 3.15e12 => $"{s / 31_536_000:E1}лет", _ => ">>INF" };
    static string FmtBig(double n) => n switch { < 1e3 => $"{n:F0}", < 1e6 => $"{n / 1e3:F1} тыс.", < 1e9 => $"{n / 1e6:F1} млн.", < 1e12 => $"{n / 1e9:F1} млрд.", < 1e18 => $"{n / 1e12:F1} трлн.", _ => $"{n:E2}" };

    static void Banner()
    {
        C(ConsoleColor.Cyan);
        Console.WriteLine("  +==================================================+");
        Console.WriteLine("  |   BRUTE FORCE TOOL v7.0  [C# unsafe + SIMD]     |");
        Console.WriteLine("  +==================================================+");
        R();
    }

    static void WriteAt(int row, params object[] parts)
    {
        int ox=Console.CursorLeft,oy=Console.CursorTop;
        try{ Console.SetCursorPosition(0,row); foreach(var p in parts) if(p is ConsoleColor cc)Console.ForegroundColor=cc; else Console.Write(p); Console.ResetColor(); }
        catch{}
        try{Console.SetCursorPosition(ox,oy);}catch{}
    }

    static void Bdg(bool on,string lbl,ConsoleColor col){if(!on)return;C(col);Console.Write($"[{lbl}] ");R();}
    static void Tip(string icon,string txt){Console.WriteLine($"  {icon} {txt}");}
    static void C(ConsoleColor c)=>Console.ForegroundColor=c;
    static void R()=>Console.ResetColor();
}