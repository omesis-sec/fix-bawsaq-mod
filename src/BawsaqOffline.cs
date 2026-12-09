// Fix BAWSAQ Offline 1.1.0 - by omesis-sec (MIT License)
// Restores the BAWSAQ stock exchange in GTA V Story Mode without Rockstar's online services.
// Target: GTA V Legacy 1.0.2372.0 / 1.0.3889.0 + Script Hook V + ScriptHookVDotNet 3.x.
//
// How the original BAWSAQ works (game scripts, build 2372):
//  * Each BAWSAQ company has a base price that the game downloaded from Rockstar's servers as a
//    "community stat" (sm_price_xxx), together with 5 history points (STAT_COMMUNITY_GET_HISTORY).
//  * Without that connection the browser page (appinternet) shows "down for maintenance".
//  * The price shown on the site (and used to buy and sell) is always: base price x local modifiers.
//    The local modifiers include the "stock events" created by Lester's assassination missions
//    (code_controller). The game applies those by itself; this mod never touches them.
//
// What this mod does:
//  1) In-memory patch of the appinternet script (no game files are modified). Every patched
//     instruction is verified against the surrounding bytes before it is written.
//  2) Inside appinternet only, STAT_COMMUNITY_GET_HISTORY is redirected to a small x64 routine that
//     returns the local price history, so the detail page and its chart work. The redirection is
//     installed only if appinternet's native table matches stock_controller's (proof that the
//     indexes are right).
//  3) A local "server": each company's base price moves every 30 in-game minutes and records a
//     history point at 00:00/08:00/16:00 (the same rhythm the game uses for the LCN market).
//     Starting prices are the last real BAWSAQ prices (April 2026). High/low/change are computed
//     with a port of the original stock_controller formulas.
//  4) Never does anything in GTA Online.
//  No on-screen messages by default (see BawsaqOffline.ini).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;

[assembly: AssemblyTitle("Fix BAWSAQ Offline")]
[assembly: AssemblyDescription("Restores the BAWSAQ stock exchange in GTA V Story Mode without online services")]
[assembly: AssemblyProduct("Fix BAWSAQ Offline")]
[assembly: AssemblyCompany("omesis-sec")]
[assembly: AssemblyCopyright("Copyright (c) 2026 omesis-sec")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

public class BawsaqOffline : Script
{
    const string MOD_VERSION = "1.1.0";

    // =====================================================================================
    // Shared stock table layout constants
    // =====================================================================================
    const int STOCK_SIZE = 36;
    const int N_STOCKS = 80;
    const int N_BAWSAQ = 39;
    const int F_IS_BAWSAQ = 8, F_PRICE = 9, F_HIST_IDX = 13, F_HIST = 14, F_HIGH = 31, F_LOW = 32, F_CHANGE = 33, F_CHANGE_PCT = 34, F_STAT = 35;
    const int RING_LEN = 16;
    const int CHIST_LEN = 5;

    // Text labels (company names) of the 39 BAWSAQ stocks.
    static readonly Dictionary<int, string> LABELS = new Dictionary<int, string>
    {
        {0, "BSS_BSTR_0"}, {1, "BSS_BSTR_2"}, {3, "BSS_BSTR_6"}, {4, "BSS_BSTR_8"}, {5, "BSS_BSTR_10"}, {6, "BSS_BSTR_12"},
        {7, "BSS_BSTR_14"}, {8, "BSS_BSTR_16"}, {9, "BSS_BSTR_17"}, {10, "BSS_BSTR_19"}, {11, "BSS_BSTR_21"}, {12, "BSS_BSTR_23"},
        {15, "BSS_BSTR_29"}, {20, "BSS_BSTR_39"}, {21, "BSS_BSTR_41"}, {22, "BSS_BSTR_43"}, {23, "BSS_BSTR_45"}, {25, "BSS_BSTR_49"},
        {27, "BSS_BSTR_53"}, {28, "BSS_BSTR_55"}, {30, "BSS_BSTR_59"}, {31, "BSS_BSTR_61"}, {32, "BSS_BSTR_63"}, {33, "BSS_BSTR_65"},
        {34, "BSS_BSTR_67"}, {35, "BSS_BSTR_69"}, {36, "BSS_BSTR_71"}, {37, "BSS_BSTR_73"}, {38, "BSS_BSTR_75"}, {39, "BSS_BSTR_77"},
        {41, "BSS_BSTR_81"}, {42, "BSS_BSTR_83"}, {43, "BSS_BSTR_85"}, {44, "BSS_BSTR_87"}, {45, "BSS_BSTR_89"}, {46, "BSS_BSTR_91"},
        {71, "BSS_BSTR_141"}, {76, "BSS_BSTR_151"}, {77, "BSS_BSTR_153"}
    };

    // =====================================================================================
    // Starting prices: the BAWSAQ listing of the original game in April 2026 (the same values were
    // already shown in November 2024; the official exchange has been frozen on them).
    // { price, movement } - the initial history is set to (price - movement) so the first listing
    // matches the real one exactly ("Price Movement" and "Avg. Change %").
    // =====================================================================================
    const string REFERENCE_SET = "2026-04";
    static readonly Dictionary<int, float[]> REFERENCE = new Dictionary<int, float[]>
    {
        {  0, new[] {   781.48f, -0.1532f } },  // AMU Ammu-Nation
        {  1, new[] {   297.76f, -0.6832f } },  // BDG Badger
        {  3, new[] {   210.27f, -0.5850f } },  // BFA BF
        {  4, new[] {   621.78f, +0.7950f } },  // BIN Binco
        {  5, new[] {     6.03f, +0.0689f } },  // BTR BitterSweet
        {  6, new[] {   219.77f, +0.6901f } },  // BLE Bleeter
        {  7, new[] {   277.64f, +0.2025f } },  // BRU Brute
        {  8, new[] {    60.90f, +0.2112f } },  // CNT CNT
        {  9, new[] {    98.69f, +0.7718f } },  // CRE Crevis
        { 10, new[] {  3751.54f, -0.0625f } },  // DGP DailyGlobe
        { 11, new[] {   221.78f, +0.1420f } },  // WAP Dept. of Water and Power
        { 12, new[] {     6.23f, +0.1007f } },  // FAC Facade
        { 15, new[] {    12.31f, +0.1092f } },  // FRT Fruit
        { 20, new[] {  3559.95f, +0.2650f } },  // LSC Los Santos Customs
        { 21, new[] {   127.70f, +0.1540f } },  // LST LS Transport
        { 22, new[] {   244.83f, +0.2725f } },  // LTD LTD Oil
        { 23, new[] {   216.71f, +0.1533f } },  // MAI Maibatsu
        { 25, new[] {  3878.09f, -0.6150f } },  // SUB Suburban
        { 27, new[] {   145.55f, -0.0123f } },  // PIS Pisswasser
        { 28, new[] {  3682.01f, -0.0525f } },  // PON Ponsonbys
        { 30, new[] {   228.61f, +0.7125f } },  // RON RON Oil
        { 31, new[] {   183.77f, -0.4988f } },  // SHT Schyster
        { 32, new[] {   247.08f, +0.1491f } },  // SPU Sprunk
        { 33, new[] {   331.64f, +0.5325f } },  // TNK Tinkle
        { 34, new[] {   218.61f, +0.1825f } },  // WIW WIWANG
        { 35, new[] {   285.45f, +0.8325f } },  // UMA Ubermacht
        { 36, new[] {   161.64f, +0.6420f } },  // VAP Vapid
        { 37, new[] {  3817.42f, -0.1425f } },  // VOM Vom Feuer
        { 38, new[] {   245.58f, +0.3225f } },  // WZL Weazel
        { 39, new[] {    32.09f, +0.1346f } },  // WIZ Whiz
        { 41, new[] {   198.33f, -0.1544f } },  // ZIT Zit
        { 42, new[] {   299.48f, -0.0849f } },  // SHK Shark
        { 43, new[] {   583.98f, -0.2250f } },  // BET Betta Pharmaceuticals
        { 44, new[] {  3862.35f, +0.1725f } },  // PMP Pump & Run
        { 45, new[] {   162.07f, +0.1825f } },  // GOT Grain of Truth
        { 46, new[] {     6.75f, -0.0348f } },  // EYE Eyefind
        { 71, new[] {    99.72f, -0.0325f } },  // HVY HVY Industries
        { 76, new[] {  3846.70f, -0.3150f } },  // SHR Shrewsbury
        { 77, new[] {    33.72f, -0.1984f } },  // HAL Hawk & Little
    };

    // =====================================================================================
    // Market model (local "server")
    // =====================================================================================
    const int STEP_MINUTES = 30;          // same step as the LCN activity update
    const int CLOSE_MINUTES = 480;        // history point at 00:00/08:00/16:00 (same as the LCN close)
    const int MAX_CATCHUP_STEPS = 64;     // sleeping 12 h = 24 steps
    const double REVERSION = 0.02;        // per step, pulls the price towards the company's level
    const double ANCHOR_VOL = 0.002;      // per step, slow random drift of the company's level
    const double ANCHOR_REVERSION = 0.001;// per step, keeps the level around the reference price
    const double ANCHOR_MIN = 0.5, ANCHOR_MAX = 2.0;   // level limits (x reference price)
    const double PRICE_MIN = 0.25, PRICE_MAX = 4.0;    // price limits (x reference price)
    const int SYNC_MS = 2000;             // high/low/change refresh
    const int WRITE_MS = 250;

    // =====================================================================================
    // Per-build game data (globals, program headers, native indexes and appinternet patches).
    // NATIVE = 2C pp ii ii.
    // Build 2372: PUSH_CONST_0 = 6E, PUSH_CONST_1 = 6F.
    // Build 3889: PUSH_CONST_0 = 71, PUSH_CONST_1 = 72.
    // =====================================================================================
    class ProgSig { public uint Hash, CodeLen, Natives, Statics; }
    class Patch { public int Pc; public byte[] Prev, Orig, Next, New; }

    class BuildProfile
    {
        public string Version;
        public int Stocks;                    // stock table [80] x 36
        public int GMaint;                    // "down for maintenance" flag
        public int GCommunityStats;           // [39] x 7, field 0 = joaat("sm_price_xxx")
        public int GCash;                     // [3] character cash
        public int Saved;                     // saved globals
        public int StkOff;                    // stock market data offset in saved globals
        public int MissionFlagsOff;           // mission flags offset in saved globals
        public int FlagArr58Off;              // flag array offset in saved globals

        public int Stk { get { return Saved + StkOff; } }
        public int EvCount { get { return Stk + 442; } }
        public int EvStock { get { return Stk + 443; } }
        public int EvTime { get { return Stk + 452; } }
        public int EvFlags { get { return Stk + 461; } }
        public int PfShares0 { get { return Stk + 22; } }
        public int PfValue0 { get { return Stk + 11; } }
        public int PfShares1 { get { return Stk + 55; } }
        public int PfValue1 { get { return Stk + 44; } }
        public int PfShares2 { get { return Stk + 88; } }
        public int PfValue2 { get { return Stk + 77; } }
        public int MissionFlags { get { return Saved + MissionFlagsOff; } }
        public int FlagArr58 { get { return Saved + FlagArr58Off; } }

        public ProgSig AppInternet, StockCtrl;
        public int AiNatHistory, AiNatSignedOnline, AiNatRos;
        public int ScNatHistory, ScNatSignedOnline, ScNatRos;
        public Patch[] PatchesMain, PatchesGraph;
    }

    const ulong NATIVE_SCRIPT_REFS = 0x2C83A9DA6BFFC4F9;      // _GET_NUMBER_OF_REFERENCES_OF_SCRIPT_WITH_NAME_HASH
    const ulong NATIVE_GAME_IN_PROGRESS = 0x10FAB35428CCC9D7; // NETWORK_IS_GAME_IN_PROGRESS

    static byte[] Hex(string s)
    {
        string[] p = s.Split(' ');
        byte[] b = new byte[p.Length];
        for (int i = 0; i < p.Length; i++) b[i] = byte.Parse(p[i], NumberStyles.HexNumber);
        return b;
    }

    static Patch P(int pc, string prev, string orig, string next, string nw)
    {
        Patch p = new Patch();
        p.Pc = pc; p.Prev = Hex(prev); p.Orig = Hex(orig); p.Next = Hex(next); p.New = Hex(nw);
        return p;
    }

    static readonly BuildProfile[] PROFILES = new BuildProfile[]
    {
        new BuildProfile
        {
            Version = "1.0.2372.0",
            Stocks = 54397,
            GMaint = 62083,
            GCommunityStats = 57278,
            GCash = 59272,
            Saved = 112293,
            StkOff = 20562,
            MissionFlagsOff = 9083 + 330,
            FlagArr58Off = 9083 + 99 + 58,
            AppInternet = new ProgSig { Hash = 0x6A172273, CodeLen = 0x14AE3B, Natives = 722, Statics = 0x7D6 },
            StockCtrl = new ProgSig { Hash = 0xC9833B07, CodeLen = 0x95A8, Natives = 75, Statics = 0x22 },
            AiNatHistory = 115, AiNatSignedOnline = 561, AiNatRos = 45,
            ScNatHistory = 47, ScNatSignedOnline = 71, ScNatRos = 65,
            // Group A: opens the page and keeps the sync timer from re-enabling "maintenance".
            PatchesMain = new Patch[]
            {
                P(0x13191C, "55 23 01 56 3E 00", "2C 01 02 31", "06 2A 06 56", "6F 00 00 00"),
                P(0x148E84, "6D 08 20 56 35 00", "2C 01 02 31", "06 56 07 00", "6F 00 00 00"),
                P(0x148E93, "54 83 F2 2E 00 00", "2C 01 00 2D", "06 56 07 00", "6F 00 00 00"),
                P(0x148EA9, "86 E7 06 56 10 00", "2C 01 01 6D", "56 09 00 38", "6E 00 00 00"),
            },
            // Group B: enables the company detail page / chart. Only applied together with the history hook.
            PatchesGraph = new Patch[]
            {
                P(0x134228, "01 2D 04 0D 00 00", "2C 01 02 31", "06 2A 06 56", "6F 00 00 00"),
                P(0x134232, "06 2A 06 56 06 00", "2C 01 00 2D", "06 20 56 03", "6F 00 00 00"),
            },
        },
        new BuildProfile
        {
            Version = "1.0.3889.0",
            Stocks = 57362,
            GMaint = 65048,
            GCommunityStats = 60243,
            GCash = 62237,
            Saved = 114963,
            StkOff = 20573,
            MissionFlagsOff = 9094 + 330,
            FlagArr58Off = 9094 + 99 + 58,
            AppInternet = new ProgSig { Hash = 0x6A172273, CodeLen = 0x2F61C0, Natives = 1303, Statics = 0x88B },
            StockCtrl = new ProgSig { Hash = 0xC9833B07, CodeLen = 0x957E, Natives = 74, Statics = 0x33 },
            AiNatHistory = 544, AiNatSignedOnline = 604, AiNatRos = 1065,
            ScNatHistory = 47, ScNatSignedOnline = 71, ScNatRos = 65,
            // Group A: opens the page and keeps the sync timer from re-enabling "maintenance".
            PatchesMain = new Patch[]
            {
                P(0x2DAE3A, "EF 2E 01 56 3E 00", "2C 01 02 5C", "06 2A 06 56", "72 00 00 00"),
                P(0x2F5BC7, "70 08 20 56 35 00", "2C 01 02 5C", "06 56 07 00", "72 00 00 00"),
                P(0x2F5BD6, "54 18 FE 2E 00 00", "2C 01 04 29", "06 56 07 00", "72 00 00 00"),
                P(0x2F5BEC, "1B F3 06 56 10 00", "2C 01 01 86", "56 09 00 38", "71 00 00 00"),
            },
            // Group B: enables the company detail page / chart. Only applied together with the history hook.
            PatchesGraph = new Patch[]
            {
                P(0x2DD71F, "01 2D 04 0D 00 00", "2C 01 02 5C", "06 2A 06 56", "72 00 00 00"),
                P(0x2DD729, "06 2A 06 56 06 00", "2C 01 04 29", "06 20 56 03", "72 00 00 00"),
            },
        },
    };

    static string SupportedVersions()
    {
        string[] v = new string[PROFILES.Length];
        for (int i = 0; i < PROFILES.Length; i++) v[i] = PROFILES[i].Version;
        return string.Join(", ", v);
    }

    static BuildProfile FindProfile(string version)
    {
        foreach (BuildProfile p in PROFILES)
            if (p.Version == version) return p;
        return null;
    }

    enum PState { Unknown, Original, Patched }

    // x64 replacement for STAT_COMMUNITY_GET_HISTORY(hash, idx, float* out), used by appinternet only.
    // rcx = scrNativeCallContext* (+0 return pointer, +0x10 arguments). Table at +0x100: [count] and
    // 32-byte entries from +0x110 { uint hash; float hist[5]; pad }. Returns TRUE and writes hist[idx].
    static readonly byte[] STUB = new byte[]
    {
        0x48, 0x8B, 0x41, 0x10, 0x8B, 0x10, 0x44, 0x8B, 0x40, 0x08, 0x4C, 0x8B, 0x48, 0x10, 0x4C, 0x8D, 0x15, 0xEB, 0x00, 0x00,
        0x00, 0x45, 0x8B, 0x1A, 0x49, 0x83, 0xC2, 0x10, 0x45, 0x85, 0xDB, 0x74, 0x2C, 0x41, 0x39, 0x12, 0x74, 0x09, 0x49, 0x83,
        0xC2, 0x20, 0x41, 0xFF, 0xCB, 0xEB, 0xED, 0x41, 0x83, 0xF8, 0x04, 0x77, 0x18, 0x43, 0x8B, 0x44, 0x82, 0x04, 0x4D, 0x85,
        0xC9, 0x74, 0x03, 0x41, 0x89, 0x01, 0x48, 0x8B, 0x01, 0x48, 0xC7, 0x00, 0x01, 0x00, 0x00, 0x00, 0xC3, 0x48, 0x8B, 0x01,
        0x48, 0xC7, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC3
    };
    const int STUB_TABLE = 0x100;

    // =====================================================================================
    // kernel32
    // =====================================================================================
    [StructLayout(LayoutKind.Sequential)]
    struct MBI
    {
        public IntPtr BaseAddress; public IntPtr AllocationBase; public uint AllocationProtect; public uint Pad1;
        public IntPtr RegionSize; public uint State; public uint Protect; public uint Type; public uint Pad2;
    }

    [DllImport("kernel32.dll")] static extern IntPtr VirtualQuery(IntPtr addr, out MBI info, IntPtr len);
    [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, [Out] byte[] buf, IntPtr size, out IntPtr read);
    [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr written);

    static readonly IntPtr PROC = GetCurrentProcess();

    static byte[] Read(long addr, int n)
    {
        if (addr <= 0) return null;
        byte[] b = new byte[n];
        IntPtr r;
        if (!ReadProcessMemory(PROC, new IntPtr(addr), b, new IntPtr(n), out r) || r.ToInt64() != n) return null;
        return b;
    }

    static long ReadI64(long addr)
    {
        byte[] b = Read(addr, 8);
        return b == null ? 0 : BitConverter.ToInt64(b, 0);
    }

    static bool Write(long addr, byte[] b)
    {
        IntPtr w;
        return WriteProcessMemory(PROC, new IntPtr(addr), b, new IntPtr(b.Length), out w) && w.ToInt64() == b.Length;
    }

    static bool Eq(byte[] buf, int off, byte[] pat)
    {
        for (int i = 0; i < pat.Length; i++) if (buf[off + i] != pat[i]) return false;
        return true;
    }

    static bool HeaderOk(byte[] h, int o, ProgSig s)
    {
        return BitConverter.ToUInt32(h, o + 0x58) == s.Hash
            && BitConverter.ToUInt32(h, o + 0x1C) == s.CodeLen
            && BitConverter.ToUInt32(h, o + 0x2C) == s.Natives
            && BitConverter.ToUInt32(h, o + 0x24) == s.Statics;
    }

    static bool ProgOk(long prog, ProgSig s)
    {
        byte[] h = Read(prog, 0x60);
        return h != null && HeaderOk(h, 0, s);
    }

    static long CodeAddr(long prog, ProgSig s, int pc)
    {
        byte[] h = Read(prog, 0x60);
        if (h == null || !HeaderOk(h, 0, s)) return 0;
        long blocks = BitConverter.ToInt64(h, 0x10);
        long page = ReadI64(blocks + 8L * (pc >> 14));
        if (page <= 0) return 0;
        return page + (pc & 0x3FFF);
    }

    static long NativeSlot(long prog, ProgSig s, int index)
    {
        byte[] h = Read(prog, 0x60);
        if (h == null || !HeaderOk(h, 0, s)) return 0;
        long natives = BitConverter.ToInt64(h, 0x40);
        return natives <= 0 ? 0 : natives + 8L * index;
    }

    static PState Check(long prog, ProgSig s, Patch p, out long addr)
    {
        addr = CodeAddr(prog, s, p.Pc);
        if (addr == 0) return PState.Unknown;
        byte[] b = Read(addr - 6, 14);
        if (b == null || !Eq(b, 0, p.Prev) || !Eq(b, 10, p.Next)) return PState.Unknown;
        if (Eq(b, 6, p.Orig)) return PState.Original;
        if (Eq(b, 6, p.New)) return PState.Patched;
        return PState.Unknown;
    }

    static int ApplyGroup(long prog, ProgSig s, Patch[] group)   // -1 = failed (nothing written), else bytes written
    {
        long[] addrs = new long[group.Length];
        PState[] st = new PState[group.Length];
        for (int i = 0; i < group.Length; i++)
        {
            st[i] = Check(prog, s, group[i], out addrs[i]);
            if (st[i] == PState.Unknown) return -1;
        }
        int written = 0;
        for (int i = 0; i < group.Length; i++)
            if (st[i] == PState.Original)
            {
                if (!Write(addrs[i], group[i].New)) return -1;
                written++;
            }
        return written;
    }

    static void RevertGroup(long prog, ProgSig s, Patch[] group)
    {
        foreach (Patch p in group)
        {
            long addr;
            if (Check(prog, s, p, out addr) == PState.Patched) Write(addr, p.Orig);
        }
    }

    static volatile bool cancelScan;

    // Scans private RW memory for the script program headers (background thread, read only).
    static List<long>[] ScanForPrograms(BuildProfile bp)
    {
        ProgSig aiSig = bp.AppInternet, scSig = bp.StockCtrl;
        byte aiB0 = (byte)(aiSig.Hash & 0xFF), scB0 = (byte)(scSig.Hash & 0xFF);
        List<long> ai = new List<long>(), sc = new List<long>();
        const int CHUNK = 8 << 20;
        byte[] buf = new byte[CHUNK + 0x60];
        long addr = 0x10000, max = 0x7FFFFFFF0000;
        int mbiSize = Marshal.SizeOf(typeof(MBI));
        MBI m;
        while (addr < max && !cancelScan)
        {
            if (VirtualQuery(new IntPtr(addr), out m, new IntPtr(mbiSize)) == IntPtr.Zero) break;
            long rbase = m.BaseAddress.ToInt64(), rsize = m.RegionSize.ToInt64();
            if (rsize <= 0) break;
            bool rw = m.State == 0x1000 && m.Type == 0x20000 && (m.Protect & 0xFF) == 0x04 && (m.Protect & 0x100) == 0;
            if (rw)
            {
                for (long off = 0; off < rsize && !cancelScan; off += CHUNK)
                {
                    int n = (int)Math.Min((long)CHUNK + 0x60, rsize - off);
                    IntPtr r;
                    if (!ReadProcessMemory(PROC, new IntPtr(rbase + off), buf, new IntPtr(n), out r)) continue;
                    n = (int)r.ToInt64();
                    int limit = Math.Min(n - 4, CHUNK + 0x58);
                    for (int i = 0x58; i <= limit; i += 8)
                    {
                        byte b0 = buf[i];
                        if (b0 != aiB0 && b0 != scB0) continue;
                        uint hv = BitConverter.ToUInt32(buf, i);
                        int p = i - 0x58;
                        if (p + 0x60 > n) continue;
                        if (hv == aiSig.Hash && HeaderOk(buf, p, aiSig)) ai.Add(rbase + off + p);
                        else if (hv == scSig.Hash && HeaderOk(buf, p, scSig)) sc.Add(rbase + off + p);
                    }
                }
            }
            addr = rbase + rsize;
        }
        return new List<long>[] { ai, sc };
    }

    // =====================================================================================
    // State
    // =====================================================================================
    class Stock
    {
        public int Idx, StatIdx;
        public uint StatHash;
        public string Label, Name;
        public float Reference;                       // starting price (limits are relative to it)
        public float Base, Anchor;
        public float[] Hist = new float[CHIST_LEN];   // "community" history: [0] oldest .. [4] newest
        public float[] Ring = new float[RING_LEN];    // f_14[16]; the listing shows f_14[f_13]
        public int RingIdx;                           // f_13
        public double Vol;
    }

    readonly Random rnd = new Random();
    BuildProfile profile;
    List<Stock> stocks;
    bool started, active;
    string disabledReason = "";
    string layoutMsg = "";
    long lastClockMin = long.MinValue;
    int nextWrite, nextSync, nextPatchCheck, nextScanAllowed, nextDiagLog, nextSave;
    bool dirty;

    Task<List<long>[]> scanTask;
    readonly List<long> aiProgs = new List<long>();
    long scProg;
    int scans, patchWrites, scanStartedAt;
    bool patchLogged;
    string lastPatchInfo = "waiting for the phone browser";
    string hookInfo = "not installed";

    static long stubAddr;                                                          // executable memory (never freed)
    readonly Dictionary<long, long> hookOriginal = new Dictionary<long, long>();   // slot -> original handler
    long moduleBase, moduleEnd;
    string gameVersion = "";

    // settings (BawsaqOffline.ini)
    bool cfgEnabled = true, cfgNotifications = false, cfgLog = true;
    Keys cfgDebugKey = Keys.None;

    public BawsaqOffline()
    {
        cancelScan = false;
        Tick += OnTick;
        KeyDown += OnKeyDown;
        Aborted += OnAborted;
        Interval = 0;
        try
        {
            ProcessModule mm = Process.GetCurrentProcess().MainModule;
            moduleBase = mm.BaseAddress.ToInt64();
            moduleEnd = moduleBase + mm.ModuleMemorySize;
            gameVersion = (mm.FileVersionInfo.FileVersion ?? "").Trim();
        }
        catch (Exception) { }
        LoadSettings();
        RotateLog();
    }

    static GlobalVariable G(int i) { return GlobalVariable.Get(i); }
    static int GI(int i) { return G(i).Read<int>(); }
    // Floats are written as raw IEEE-754 bits (GlobalVariable.Write<float> converts to int in some SHVDN versions).
    static void WriteF(int i, float v) { G(i).Write<int>(BitConverter.ToInt32(BitConverter.GetBytes(v), 0)); }
    static float ReadF(int i) { return BitConverter.ToSingle(BitConverter.GetBytes(G(i).Read<int>()), 0); }
    int F(int i, int f) { return profile.Stocks + 1 + i * STOCK_SIZE + f; }
    static int Arr(int header, int i) { return header + 1 + i; }

    string DataFile { get { return Path.Combine(BaseDirectory, "BawsaqOffline.market.txt"); } }
    string LogFile { get { return Path.Combine(BaseDirectory, "BawsaqOffline.log"); } }
    string IniFile { get { return Path.Combine(BaseDirectory, "BawsaqOffline.ini"); } }

    void Log(string msg)
    {
        if (!cfgLog) return;
        try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + msg + Environment.NewLine); }
        catch (Exception) { }
    }

    void RotateLog()
    {
        try
        {
            FileInfo fi = new FileInfo(LogFile);
            if (fi.Exists && fi.Length > 256 * 1024)
            {
                string old = LogFile + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(LogFile, old);
            }
        }
        catch (Exception) { }
    }

    void Notify(string msg)
    {
        if (cfgNotifications) Notification.Show("Fix BAWSAQ Offline: " + msg);
    }

    void LoadSettings()
    {
        try
        {
            if (!File.Exists(IniFile)) return;
            foreach (string raw in File.ReadAllLines(IniFile))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                int sc = val.IndexOf(';');
                if (sc >= 0) val = val.Substring(0, sc).Trim();
                bool b = val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1";
                switch (key)
                {
                    case "enabled": cfgEnabled = b; break;
                    case "shownotifications": cfgNotifications = b; break;
                    case "writelog": cfgLog = b; break;
                    case "debugkey":
                        Keys k;
                        cfgDebugKey = (val.Length > 0 && Enum.TryParse(val, true, out k)) ? k : Keys.None;
                        break;
                }
            }
        }
        catch (Exception) { }
    }

    // =====================================================================================
    // Startup checks
    // =====================================================================================
    bool CheckLayout(BuildProfile bp)
    {
        StringBuilder sb = new StringBuilder();
        bool ok = true;
        int size = GI(bp.Stocks);
        int bawsaq = 0;
        if (size == N_STOCKS)
            for (int i = 0; i < N_STOCKS; i++) if (GI(bp.Stocks + 1 + i * STOCK_SIZE + F_IS_BAWSAQ) == 1) bawsaq++;
        sb.Append("table=" + size + " bawsaq=" + bawsaq);
        ok &= size == N_STOCKS && bawsaq == N_BAWSAQ;
        if (ok)
        {
            int hist = GI(bp.Stocks + 1 + F_HIST); sb.Append(" ring=" + hist); ok &= hist == RING_LEN;
            for (int i = 0; i < N_STOCKS && ok; i++)
                if (GI(bp.Stocks + 1 + i * STOCK_SIZE + F_IS_BAWSAQ) == 1 && !REFERENCE.ContainsKey(i)) { ok = false; sb.Append(" unknown stock " + i); }
        }
        int[][] arrays = new int[][]
        {
            new int[] { bp.EvStock, 8 }, new int[] { bp.EvTime, 8 }, new int[] { bp.EvFlags, 8 },
            new int[] { bp.PfShares0, 10 }, new int[] { bp.PfValue0, 10 }, new int[] { bp.PfShares1, 10 },
            new int[] { bp.PfValue1, 10 }, new int[] { bp.PfShares2, 10 }, new int[] { bp.PfValue2, 10 }
        };
        foreach (int[] a in arrays)
        {
            int v = GI(a[0]);
            if (v != a[1]) { ok = false; sb.Append(" arr@" + a[0] + "=" + v); }
        }
        int missions = GI(bp.MissionFlags), f58 = GI(bp.FlagArr58), cs = GI(bp.GCommunityStats), cash = GI(bp.GCash);
        sb.Append(" missions=" + missions + " f58=" + f58 + " stats=" + cs + " cash=" + cash);
        ok &= missions > 93 && missions < 1000 && f58 > 131 && f58 < 100000 && cs == N_BAWSAQ && cash >= 3 && cash <= 8;
        layoutMsg = sb.ToString();
        return ok;
    }

    void InitStocks()
    {
        stocks = new List<Stock>();
        for (int i = 0; i < N_STOCKS; i++)
        {
            if (GI(F(i, F_IS_BAWSAQ)) != 1) continue;
            Stock s = new Stock();
            s.Idx = i;
            s.StatIdx = GI(F(i, F_STAT));
            s.StatHash = (s.StatIdx >= 0 && s.StatIdx < N_BAWSAQ) ? unchecked((uint)GI(profile.GCommunityStats + 1 + s.StatIdx * 7)) : 0;
            string lab;
            s.Label = LABELS.TryGetValue(i, out lab) ? lab : "BSS_BSTR_" + (2 * i);
            s.Name = Game.GetLocalizedString(s.Label);
            if (string.IsNullOrEmpty(s.Name)) s.Name = s.Label;
            s.Reference = REFERENCE[i][0];
            // volatility per 30-min step: penny stocks move proportionally more
            if (s.Reference < 15f) s.Vol = 0.008;
            else if (s.Reference < 100f) s.Vol = 0.005;
            else s.Vol = 0.003 + 0.0005 * (i % 3);
            stocks.Add(s);
        }
        LoadState();
        UpdateStubTable();
        SaveState();
    }

    void ResetStock(Stock s)
    {
        float[] r = REFERENCE[s.Idx];
        s.Base = r[0];
        s.Anchor = r[0];
        float h = r[0] - r[1];
        if (h <= 0f) h = r[0];
        for (int j = 0; j < CHIST_LEN; j++) s.Hist[j] = h;
        for (int j = 0; j < RING_LEN; j++) s.Ring[j] = r[0];
        s.RingIdx = 0;
    }

    void LoadState()
    {
        Dictionary<int, string[]> rows = new Dictionary<int, string[]>();
        string set = "";
        try
        {
            if (File.Exists(DataFile))
                foreach (string line in File.ReadAllLines(DataFile))
                {
                    string t = line.Trim();
                    if (t.StartsWith("#reference;")) { set = t.Substring(11).Trim(); continue; }
                    if (t.StartsWith("#clock;"))
                    {
                        long c;
                        if (long.TryParse(t.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out c)) lastClockMin = c;
                        continue;
                    }
                    if (t.Length == 0 || t[0] == '#') continue;
                    string[] p = t.Split(';');
                    int idx;
                    if (p.Length >= 1 + 2 + CHIST_LEN + 1 + RING_LEN && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx)) rows[idx] = p;
                }
        }
        catch (Exception ex) { Log("could not read market data: " + ex.Message); }

        bool fresh = set != REFERENCE_SET;
        if (fresh) lastClockMin = long.MinValue;
        int loadedCount = 0;
        foreach (Stock s in stocks)
        {
            string[] p;
            bool loaded = false;
            if (!fresh && rows.TryGetValue(s.Idx, out p))
            {
                int k = 1;
                s.Base = Pf(p[k++]); s.Anchor = Pf(p[k++]);
                for (int j = 0; j < CHIST_LEN; j++) s.Hist[j] = Pf(p[k++]);
                int ri; int.TryParse(p[k++], NumberStyles.Integer, CultureInfo.InvariantCulture, out ri);
                s.RingIdx = ((ri % RING_LEN) + RING_LEN) % RING_LEN;
                for (int j = 0; j < RING_LEN; j++) s.Ring[j] = Pf(p[k++]);
                loaded = s.Base > 0f && s.Anchor > 0f;
                for (int j = 0; j < CHIST_LEN && loaded; j++) loaded = s.Hist[j] > 0f;
            }
            if (loaded) loadedCount++;
            else ResetStock(s);
            for (int j = 0; j < RING_LEN; j++) if (s.Ring[j] <= 0f) s.Ring[j] = s.Base;
        }
        Log(fresh ? "market initialised with the reference prices (" + REFERENCE_SET + ")" : "market data loaded (" + loadedCount + "/" + stocks.Count + " stocks)");
    }

    static float Pf(string s)
    {
        float v;
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        return v;
    }

    void SaveState()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Fix BAWSAQ Offline " + MOD_VERSION + " - market data. Delete this file to restart the market from the reference prices.");
            sb.AppendLine("#reference;" + REFERENCE_SET);
            sb.AppendLine("#clock;" + lastClockMin.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# index;base;level;hist0(oldest)..hist4(newest);ringIndex;ring[0..15];name");
            foreach (Stock s in stocks)
            {
                sb.Append(s.Idx.ToString(CultureInfo.InvariantCulture));
                sb.Append(';').Append(s.Base.ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append(';').Append(s.Anchor.ToString("0.0000", CultureInfo.InvariantCulture));
                for (int j = 0; j < CHIST_LEN; j++) sb.Append(';').Append(s.Hist[j].ToString("0.0000", CultureInfo.InvariantCulture));
                sb.Append(';').Append(s.RingIdx.ToString(CultureInfo.InvariantCulture));
                for (int j = 0; j < RING_LEN; j++) sb.Append(';').Append(s.Ring[j].ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append(';').Append(s.Name.Replace(';', ','));
                sb.AppendLine();
            }
            string tmp = DataFile + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            if (File.Exists(DataFile)) File.Delete(DataFile);
            File.Move(tmp, DataFile);
            dirty = false;
        }
        catch (Exception ex) { Log("could not save market data: " + ex.Message); }
    }

    // =====================================================================================
    // Port of the original logic (stock_controller func_5 / func_6 / func_7 / func_8 / func_9 / func_10)
    // =====================================================================================
    bool MissionFlag(int n) { return GI(profile.MissionFlags + 1 + n * 6) != 0; }          // func_10
    static bool Bit(int v, int b) { return ((v >> b) & 1) != 0; }

    float EventCurve(int timeLeft, int flags)                                              // func_9
    {
        float f0 = 0f;
        if (timeLeft < 1) return 1f;
        bool invert = Bit(flags, 0);
        float t = (float)timeLeft;
        int units = 0;
        if (Bit(flags, 3)) units++;
        if (Bit(flags, 4)) units += 2;
        if (Bit(flags, 5)) units += 4;
        if (Bit(flags, 20)) units += 8;
        float total = (float)(3 * units);
        if (Bit(flags, 2)) total = total * 7f;
        if (Bit(flags, 1))
        {
            if (MissionFlag(21)) return 1f;
        }
        else if (total < 1f) return 1f;
        float prog = 1f - (t / total);
        if (Bit(flags, 16)) f0 = f0 - 0.5f;
        if (Bit(flags, 17)) f0 = f0 - 0.25f;
        if (Bit(flags, 18)) f0 = f0 - 0.1f;
        if (Bit(flags, 19)) f0 = f0 - 0.33f;
        if (invert) f0 = -f0;
        if (!Bit(flags, 1))
        {
            if (Bit(flags, 6))
            {
                float a = 0f;
                if (Bit(flags, 8)) a = a + 0.5f;
                if (Bit(flags, 9)) a = a + 0.25f;
                if (Bit(flags, 10)) a = a + 0.125f;
                if (prog < a)
                {
                    float k = prog / a;
                    if (Bit(flags, 7)) { k = 1f - k; k = k * k; k = 1f - k; }
                    f0 = f0 * k;
                }
            }
            if (Bit(flags, 11))
            {
                float b = 0f;
                if (Bit(flags, 13)) b = b + 0.5f;
                if (Bit(flags, 14)) b = b + 0.25f;
                if (Bit(flags, 15)) b = b + 0.125f;
                float start = 1f - b;
                if (prog > start)
                {
                    float k = (prog - start) / b;
                    if (Bit(flags, 12)) k = k * k;
                    f0 = f0 * (1f - k);
                }
            }
        }
        return 1f + f0;
    }

    int PortfolioShares(int ch, int stockIdx)                                              // func_8
    {
        if (stockIdx < 0 || stockIdx > 9) return 0;
        switch (ch)
        {
            case 0: return GI(Arr(profile.PfShares0, stockIdx));
            case 1: return GI(Arr(profile.PfShares1, stockIdx));
            case 2: return GI(Arr(profile.PfShares2, stockIdx));
        }
        return 0;
    }

    float Modifier(int idx)                                                                // func_7
    {
        float f0 = 1f;
        switch (idx)
        {
            case 61:
                if (GI(Arr(profile.FlagArr58, 131)) != 0) f0 = 0.5f;
                break;
            case 73:
                if (MissionFlag(25)) f0 = f0 * 3f;
                else
                {
                    if (MissionFlag(74) || MissionFlag(75)) f0 = f0 * 0.95f;
                    if (MissionFlag(14)) f0 = f0 * 0.98f;
                    if (MissionFlag(16)) f0 = f0 * 0.98f;
                    if (MissionFlag(48)) f0 = f0 * 0.98f;
                    if (MissionFlag(24)) f0 = f0 * 0.98f;
                    if (MissionFlag(27)) f0 = f0 * 0.5f;
                }
                break;
            case 66:
                if (MissionFlag(49)) f0 = f0 * 0.5f;
                if (MissionFlag(10)) f0 = f0 * 0.95f;
                break;
            case 59:
                if (MissionFlag(93)) { if (!MissionFlag(47)) f0 = f0 * 0.9f; }
                if (MissionFlag(38)) { if (!MissionFlag(28)) f0 = f0 * 0.9f; }
                if (MissionFlag(84)) { if (!MissionFlag(28)) f0 = f0 * 0.9f; }
                break;
            case 69:
                if (MissionFlag(90)) { if (!MissionFlag(14)) f0 = f0 * 0.7f; }
                break;
            case 16:
                if (MissionFlag(28)) f0 = f0 * 2f;
                break;
            case 52:
                if (MissionFlag(93)) { if (!MissionFlag(28)) f0 = f0 * 0.6f; }
                break;
            case 56:
                if (MissionFlag(61)) { if (!MissionFlag(49)) f0 = f0 * 0.5f; }
                break;
        }
        if (GI(profile.EvCount) < 1) return f0;
        int ev = -1;
        for (int i = 0; i < 8; i++) if (GI(Arr(profile.EvStock, i)) == idx) ev = i;
        if (ev > -1) f0 = EventCurve(GI(Arr(profile.EvTime, ev)), GI(Arr(profile.EvFlags, ev)));
        if (f0 > 1f)
        {
            float gain = f0 - 1f;
            int a = PortfolioShares(0, idx), b = PortfolioShares(1, idx), c = PortfolioShares(2, idx);
            if (unchecked(a + b + c) > 0)
            {
                int total = unchecked(GI(Arr(profile.GCash, 0)) + GI(Arr(profile.GCash, 1)) + GI(Arr(profile.GCash, 2)));
                for (int i = 0; i < 10; i++)
                {
                    if (GI(Arr(profile.PfShares0, i)) > 0) total = unchecked(total + (int)Math.Floor(ReadF(Arr(profile.PfValue0, i))));
                    if (GI(Arr(profile.PfShares1, i)) > 0) total = unchecked(total + (int)Math.Floor(ReadF(Arr(profile.PfValue1, i))));
                    if (GI(Arr(profile.PfShares2, i)) > 0) total = unchecked(total + (int)Math.Floor(ReadF(Arr(profile.PfValue2, i))));
                }
                const int LOW = 700000000, HIGH = 1000000000;
                if (total > HIGH) gain = 0f;
                else if (total < LOW) gain = 1f;
                else gain = gain * (1f - ((float)(total - LOW) / (float)(HIGH - LOW)));
            }
            f0 = 1f + gain;
        }
        return f0;
    }

    float DisplayPrice(Stock s)                                                            // func_6
    {
        float v = s.Base * Modifier(s.Idx);
        // +0.001 cent guards against float error on prices stored with 2 decimals (327.30 -> 327.29)
        return (float)Math.Floor(v * 100f + 0.001f) / 100f;
    }

    void SyncStock(Stock s)                                                                // func_5 (one stock)
    {
        float high = s.Base, low = s.Base;
        float sum = s.Hist[0];
        for (int k = 1; k < CHIST_LEN; k++)
        {
            float v = s.Hist[k];
            if (v > high) high = v;
            if (v < low) low = v;
            sum = sum + v;
        }
        float avg = sum / 5f;
        float disp = DisplayPrice(s);
        if (disp > high) high = disp;
        if (disp < low) low = disp;
        float change = disp - avg;
        WriteF(F(s.Idx, F_HIGH), high);
        WriteF(F(s.Idx, F_LOW), low);
        WriteF(F(s.Idx, F_CHANGE), change);
        WriteF(F(s.Idx, F_CHANGE_PCT), avg != 0f ? (change / avg) * 100f : 0f);
    }

    // =====================================================================================
    // Local "server": base price movement on the in-game clock
    // =====================================================================================
    double Gauss()
    {
        double u1 = 1.0 - rnd.NextDouble(), u2 = rnd.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    void StepMarket(bool close)
    {
        foreach (Stock s in stocks)
        {
            double r = s.Reference;
            double a = s.Anchor * Math.Exp(ANCHOR_VOL * Gauss() + ANCHOR_REVERSION * Math.Log(r / s.Anchor));
            s.Anchor = (float)Math.Max(r * ANCHOR_MIN, Math.Min(r * ANCHOR_MAX, a));
            double p = s.Base * Math.Exp(REVERSION * Math.Log(s.Anchor / s.Base) + s.Vol * Gauss());
            p = Math.Max(r * PRICE_MIN, Math.Min(r * PRICE_MAX, p));
            s.Base = (float)Math.Max(0.01, Math.Round(p, 2));
            if (close)
            {
                // "community" history point (00:00 / 08:00 / 16:00)
                for (int k = 0; k < CHIST_LEN - 1; k++) s.Hist[k] = s.Hist[k + 1];
                s.Hist[CHIST_LEN - 1] = s.Base;
                // f_14/f_13 with the same meaning stock_controller uses for LCN (func_29)
                s.Ring[s.RingIdx] = DisplayPrice(s);
                s.RingIdx = (s.RingIdx + 1) % RING_LEN;
            }
        }
        dirty = true;
    }

    static long ClockMinutes()
    {
        int y = Function.Call<int>(Hash.GET_CLOCK_YEAR), mo = Function.Call<int>(Hash.GET_CLOCK_MONTH);
        int d = Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH), h = Function.Call<int>(Hash.GET_CLOCK_HOURS);
        int mi = Function.Call<int>(Hash.GET_CLOCK_MINUTES);
        try
        {
            DateTime t = new DateTime(Math.Max(1, Math.Min(9999, y)), Math.Max(1, Math.Min(12, mo + 1)), 1)
                .AddDays(Math.Max(0, d - 1)).AddHours(h).AddMinutes(mi);
            return (long)(t - new DateTime(1, 1, 1)).TotalMinutes;
        }
        catch (Exception) { return long.MinValue; }
    }

    void AdvanceClock()
    {
        long now = ClockMinutes();
        if (now == long.MinValue) return;
        if (lastClockMin == long.MinValue || now < lastClockMin - 60)
        {
            // first run, or a save with an earlier date was loaded: only resync the clock
            lastClockMin = now;
            dirty = true;
            return;
        }
        long cur = now / STEP_MINUTES, last = lastClockMin / STEP_MINUTES;
        if (now > lastClockMin) lastClockMin = now;
        if (cur <= last) return;
        long first = last + 1;
        if (cur - last > MAX_CATCHUP_STEPS) first = cur - MAX_CATCHUP_STEPS + 1;
        for (long k = first; k <= cur; k++)
            StepMarket((k * STEP_MINUTES) % CLOSE_MINUTES == 0);
        UpdateStubTable();
        nextSync = 0;
    }

    void WritePrices()
    {
        foreach (Stock s in stocks)
        {
            WriteF(F(s.Idx, F_PRICE), s.Base);
            // the listing shows f_14[f_13]: keep the current slot = displayed price (including mission
            // events), like stock_controller does (f_14[f_13] = func_6)
            float disp = DisplayPrice(s);
            if (disp > 0f) s.Ring[s.RingIdx] = disp;
            G(F(s.Idx, F_HIST_IDX)).Write<int>(s.RingIdx);
            for (int k = 0; k < RING_LEN; k++) WriteF(F(s.Idx, F_HIST + 1 + k), s.Ring[k]);
        }
    }

    // =====================================================================================
    // x64 history routine and appinternet native table hook
    // =====================================================================================
    bool EnsureStub()
    {
        if (stubAddr != 0) return true;
        IntPtr p = VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, 0x3000, 0x40);   // MEM_COMMIT|RESERVE, PAGE_EXECUTE_READWRITE
        if (p == IntPtr.Zero) { hookInfo = "VirtualAlloc failed"; return false; }
        Marshal.Copy(STUB, 0, p, STUB.Length);
        stubAddr = p.ToInt64();
        UpdateStubTable();
        return true;
    }

    void UpdateStubTable()
    {
        if (stubAddr == 0 || stocks == null) return;
        IntPtr t = new IntPtr(stubAddr + STUB_TABLE);
        Marshal.WriteInt32(t, 0);   // no visible entries while updating
        int n = 0;
        foreach (Stock s in stocks)
        {
            if (s.StatHash == 0) continue;
            IntPtr e = new IntPtr(stubAddr + STUB_TABLE + 0x10 + n * 0x20);
            Marshal.WriteInt32(e, unchecked((int)s.StatHash));
            for (int k = 0; k < CHIST_LEN; k++) Marshal.WriteInt32(e + 4 + 4 * k, BitConverter.ToInt32(BitConverter.GetBytes(s.Hist[k]), 0));
            n++;
        }
        Marshal.WriteInt32(t, n);
    }

    bool IsOurStub(long ptr)
    {
        if (ptr == 0) return false;
        if (ptr == stubAddr) return true;
        byte[] b = Read(ptr, 24);
        if (b == null) return false;
        for (int i = 0; i < 24; i++) if (b[i] != STUB[i]) return false;
        return true;
    }

    bool InModule(long p) { return moduleBase != 0 && p >= moduleBase && p < moduleEnd; }

    // Verifies that appinternet's native table holds the same handlers as stock_controller's
    // (proof that indexes and layout are right), then redirects STAT_COMMUNITY_GET_HISTORY.
    bool HookHistory(long ai)
    {
        if (scProg == 0 || !ProgOk(scProg, profile.StockCtrl)) { hookInfo = "waiting for stock_controller"; return false; }
        long aiHist = NativeSlot(ai, profile.AppInternet, profile.AiNatHistory), scHist = NativeSlot(scProg, profile.StockCtrl, profile.ScNatHistory);
        long aiSO = NativeSlot(ai, profile.AppInternet, profile.AiNatSignedOnline), scSO = NativeSlot(scProg, profile.StockCtrl, profile.ScNatSignedOnline);
        long aiRos = NativeSlot(ai, profile.AppInternet, profile.AiNatRos), scRos = NativeSlot(scProg, profile.StockCtrl, profile.ScNatRos);
        if (aiHist == 0 || scHist == 0 || aiSO == 0 || scSO == 0 || aiRos == 0 || scRos == 0) { hookInfo = "native table unreadable"; return false; }
        long hAiSO = ReadI64(aiSO), hScSO = ReadI64(scSO), hAiRos = ReadI64(aiRos), hScRos = ReadI64(scRos);
        long hAi = ReadI64(aiHist), hSc = ReadI64(scHist);
        if (hAiSO != hScSO || hAiRos != hScRos || !InModule(hScSO) || !InModule(hScRos) || !InModule(hSc) || hScSO == hScRos)
        {
            hookInfo = "verification failed (handlers differ)";
            return false;
        }
        if (stubAddr != 0 && hAi == stubAddr) { hookInfo = "active"; return true; }
        if (hAi != hSc && !IsOurStub(hAi)) { hookInfo = "unexpected handler in appinternet"; return false; }
        if (!EnsureStub()) return false;
        if (!Write(aiHist, BitConverter.GetBytes(stubAddr))) { hookInfo = "could not write hook"; return false; }
        if (!hookOriginal.ContainsKey(aiHist)) hookOriginal[aiHist] = hSc;
        hookInfo = "active";
        Log("history hook installed");
        return true;
    }

    void UnhookAll()
    {
        foreach (KeyValuePair<long, long> kv in hookOriginal)
        {
            long cur = ReadI64(kv.Key);
            if (cur == stubAddr) Write(kv.Key, BitConverter.GetBytes(kv.Value));
        }
        hookOriginal.Clear();
    }

    // =====================================================================================
    // Patch / scan
    // =====================================================================================
    bool AppInternetRunning()
    {
        return Function.Call<int>((Hash)NATIVE_SCRIPT_REFS, unchecked((int)profile.AppInternet.Hash)) > 0;
    }

    bool PrepareProgram(long prog, out int written)
    {
        written = 0;
        int a = ApplyGroup(prog, profile.AppInternet, profile.PatchesMain);
        if (a < 0) return false;
        written += a;
        // Chart: install the history hook first; only then enable the page (it would divide by zero otherwise).
        if (HookHistory(prog))
        {
            int b = ApplyGroup(prog, profile.AppInternet, profile.PatchesGraph);
            if (b > 0) written += b;
        }
        else RevertGroup(prog, profile.AppInternet, profile.PatchesGraph);
        return true;
    }

    void PatchLogic(int now)
    {
        if (scanTask != null)
        {
            if (!scanTask.IsCompleted) return;
            List<long>[] res = null;
            try { res = scanTask.Result; } catch (Exception ex) { lastPatchInfo = "scan error: " + ex.GetBaseException().Message; Log(lastPatchInfo); }
            scanTask = null;
            if (res != null)
            {
                foreach (long sc in res[1]) if (ProgOk(sc, profile.StockCtrl)) scProg = sc;
                int ok = 0;
                foreach (long prog in res[0])
                {
                    int w;
                    if (PrepareProgram(prog, out w))
                    {
                        ok++; patchWrites += w;
                        if (!aiProgs.Contains(prog)) aiProgs.Add(prog);
                    }
                }
                lastPatchInfo = "scan #" + scans + ": appinternet " + res[0].Count + " (" + ok + " ok), stock_controller " + res[1].Count;
                if (ok > 0 && !patchLogged)
                {
                    patchLogged = true;
                    Log("browser patched (" + lastPatchInfo + ", " + (Environment.TickCount - scanStartedAt) + " ms, chart: " + hookInfo + ")");
                    Notify("browser patched");
                }
                else if (ok == 0) Log(lastPatchInfo + " - nothing patched yet");
                if (ok == 0) nextScanAllowed = now + 5000;
            }
        }

        if (!AppInternetRunning()) return;

        if (cfgLog && now >= nextDiagLog)
        {
            nextDiagLog = now + 600000;
            Log("browser open: " + Diag(1));
        }

        bool good = false;
        for (int i = aiProgs.Count - 1; i >= 0; i--)
        {
            int w;
            if (ProgOk(aiProgs[i], profile.AppInternet) && PrepareProgram(aiProgs[i], out w)) { good = true; patchWrites += w; }
            else aiProgs.RemoveAt(i);
        }

        // without stock_controller the chart hook cannot be verified/installed: rescan every 30 s
        if (good && scProg == 0 && scanTask == null && now >= nextScanAllowed)
        {
            scans++;
            nextScanAllowed = now + 30000;
            scanStartedAt = Environment.TickCount;
            BuildProfile bp = profile;
            scanTask = Task.Factory.StartNew<List<long>[]>(() => ScanForPrograms(bp));
        }

        if (!good && scanTask == null && now >= nextScanAllowed)
        {
            scans++;
            nextScanAllowed = now + 3000;
            scanStartedAt = Environment.TickCount;
            lastPatchInfo = "searching for appinternet in memory";
            BuildProfile bp = profile;
            scanTask = Task.Factory.StartNew<List<long>[]>(() => ScanForPrograms(bp));
        }
    }

    // =====================================================================================
    // Main loop
    // =====================================================================================
    void Disable(string reason)
    {
        active = false;
        disabledReason = reason;
        Log("idle: " + reason);
        Notify("idle - " + reason);
    }

    void OnAborted(object sender, EventArgs e)
    {
        cancelScan = true;
        try { if (scanTask != null) scanTask.Wait(3000); } catch (Exception) { }
        try { UnhookAll(); } catch (Exception) { }
        try { if (stocks != null && dirty) SaveState(); } catch (Exception) { }
    }

    void OnTick(object sender, EventArgs e)
    {
        int now = Game.GameTime;

        if (!started)
        {
            if (now < 5000 || Game.IsLoading) return;
            started = true;
            Log("Fix BAWSAQ Offline " + MOD_VERSION + " - game " + (gameVersion.Length > 0 ? gameVersion : "unknown"));
            if (!cfgEnabled) { Disable("disabled in BawsaqOffline.ini"); return; }
            if (gameVersion.Length > 0)
            {
                profile = FindProfile(gameVersion);
                if (profile == null) { Disable("unsupported game version " + gameVersion + " (supported: " + SupportedVersions() + ")"); return; }
                if (!CheckLayout(profile)) { Disable("unexpected game data layout (" + layoutMsg + ")"); return; }
            }
            else
            {
                foreach (BuildProfile bp in PROFILES)
                    if (CheckLayout(bp)) { profile = bp; break; }
                if (profile == null) { Disable("unexpected game data layout (" + layoutMsg + ")"); return; }
            }
            InitStocks();
            active = true;
            Log("running (" + profile.Version + "): " + stocks.Count + " BAWSAQ stocks");
        }
        if (!active) return;
        if (Function.Call<bool>((Hash)NATIVE_GAME_IN_PROGRESS)) return;   // never touch anything in GTA Online

        G(profile.GMaint).Write<int>(0);

        if (now >= nextWrite)
        {
            nextWrite = now + WRITE_MS;
            AdvanceClock();
            WritePrices();
        }
        if (now >= nextSync)
        {
            nextSync = now + SYNC_MS;
            foreach (Stock s in stocks) SyncStock(s);
        }
        if (now >= nextPatchCheck)
        {
            nextPatchCheck = now + 500;
            PatchLogic(now);
        }
        if (dirty && now >= nextSave)
        {
            nextSave = now + 30000;
            SaveState();
        }
    }

    // =====================================================================================
    // Diagnostics (optional debug key, see BawsaqOffline.ini)
    // =====================================================================================
    string Diag(int n)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("maint=" + GI(profile.GMaint) + " events=" + GI(profile.EvCount) + " chart=" + hookInfo + " clock=" + lastClockMin);
        for (int i = 0; i < 8; i++)
        {
            int t = GI(Arr(profile.EvTime, i));
            if (t > 0) sb.Append(" [event stock " + GI(Arr(profile.EvStock, i)) + " t=" + t + " flags=0x" + GI(Arr(profile.EvFlags, i)).ToString("X") + "]");
        }
        for (int j = 0; j < Math.Min(n, stocks.Count); j++)
        {
            Stock s = stocks[j];
            sb.Append(string.Format(CultureInfo.InvariantCulture,
                " | [{0}] {1}: base={2:0.00} shown={3:0.00} high={4:0.00} low={5:0.00} change={6:0.00} ({7:0.00}%) level={8:0.00} hist={9:0.00}/{10:0.00}/{11:0.00}/{12:0.00}/{13:0.00}",
                s.Idx, s.Name, ReadF(F(s.Idx, F_PRICE)), DisplayPrice(s), ReadF(F(s.Idx, F_HIGH)), ReadF(F(s.Idx, F_LOW)),
                ReadF(F(s.Idx, F_CHANGE)), ReadF(F(s.Idx, F_CHANGE_PCT)), s.Anchor, s.Hist[0], s.Hist[1], s.Hist[2], s.Hist[3], s.Hist[4]));
        }
        return sb.ToString();
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (cfgDebugKey == Keys.None || e.KeyCode != cfgDebugKey) return;
        if (e.Shift)
        {
            aiProgs.Clear();
            nextScanAllowed = 0;
            Notification.Show("Fix BAWSAQ Offline: browser will be searched again when it is open.");
            return;
        }
        if (!active || stocks == null)
        {
            Notification.Show("Fix BAWSAQ Offline " + MOD_VERSION + "~n~~r~Idle:~w~ " + (disabledReason.Length > 0 ? disabledReason : "starting"));
            return;
        }
        Log("debug: " + Diag(stocks.Count));
        Stock s0 = stocks[0];
        Notification.Show("Fix BAWSAQ Offline " + MOD_VERSION +
            "~n~Browser: " + (AppInternetRunning() ? "open" : "closed") + " - " + lastPatchInfo +
            "~n~Chart: " + hookInfo +
            "~n~Active stock events: " + GI(profile.EvCount) +
            string.Format(CultureInfo.InvariantCulture, "~n~{0} ${1:0.00} ({2:+0.00;-0.00}%)", s0.Name, DisplayPrice(s0), ReadF(F(s0.Idx, F_CHANGE_PCT))));
    }
}
