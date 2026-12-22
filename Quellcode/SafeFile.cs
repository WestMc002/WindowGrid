// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace WindowGrid
{
    /// <summary>
    /// Dateien im eigenen Datenordner schreiben, umbenennen und löschen. Der Ordner gehört dem Benutzer, also kann ihn jedes
    /// seiner Programme ändern oder umleiten, auch während WindowGrid als Administrator läuft. Deshalb:
    /// - Der Ordner wird einmal geöffnet. Als Administrator wird am Handle geprüft, dass es wirklich dieser Ordner ist (keine
    ///   Umleitung in irgendeinem Pfadteil), und jeder weitere Schritt läuft relativ zu diesem Handle. Eine spätere Umleitung
    ///   des Pfads ändert nichts mehr.
    /// - Hilfsdatei mit zufälligem Namen, nur neu angelegt, bis zum Schluss exklusiv offen und über denselben Handle umbenannt.
    /// - Fehlt der Datenordner, wird er relativ zum ebenso geprüften übergeordneten Ordner angelegt, nie über den Pfad (seit 1.111).
    /// Grundlage: Sync Pilot 1.168 (Regel „Eigene Dateien speichern“), Ordnerbindung ergänzt am 22.12.2026 (Befunde P2 und P3).
    /// </summary>
    internal static class SafeFile
    {
        private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, DeleteAccess = 0x00010000;
        private const uint Synchronize = 0x00100000, ReadAttributes = 0x80, ListAndTraverse = 0x21;
        private const uint ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
        private const uint OpenExisting = 3, BackupSemantics = 0x02000000;
        // NtCreateFile: Vorgehen und Optionen
        private const uint NtOpen = 1, NtCreate = 2, NtOpenIf = 3;
        private const uint DirectoryFile = 0x1, WriteThrough = 0x2, SynchronousIo = 0x20, NonDirectory = 0x40, OpenReparsePoint = 0x00200000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, byte[] info, int size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint size, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInfoByHandle
        {
            public uint Attributes, CreateLow, CreateHigh, AccessLow, AccessHigh, WriteLow, WriteHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle h, out FileInfoByHandle info);

        [StructLayout(LayoutKind.Sequential)]
        private struct UnicodeString
        {
            public ushort Length, MaximumLength;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ObjectAttributes
        {
            public int Length;
            public IntPtr RootDirectory, ObjectName;
            public uint Attributes;
            public IntPtr SecurityDescriptor, SecurityQualityOfService;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoStatusBlock
        {
            public IntPtr Status, Information;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtCreateFile(out SafeFileHandle h, uint access, ref ObjectAttributes attributes, out IoStatusBlock io,
            IntPtr allocationSize, uint fileAttributes, uint share, uint disposition, uint options, IntPtr ea, uint eaLength);

        [DllImport("ntdll.dll")]
        private static extern int NtSetInformationFile(SafeFileHandle h, out IoStatusBlock io, byte[] info, int length, int infoClass);

        [DllImport("ntdll.dll")]
        private static extern int RtlNtStatusToDosError(int status);

        private static IOException Error(int code)
        {
            return new IOException(new Win32Exception(code).Message, unchecked((int)0x80070000) | code);
        }

        /// <summary>
        /// Zielordner öffnen; alle weiteren Schritte laufen relativ zu diesem Handle. Mit check (automatische Schreibvorgänge)
        /// muss der Handle als Administrator genau diesen Ordner zeigen, sonst wird nichts angelegt, ersetzt oder gelöscht.
        /// Mit create wird ein fehlender Ordner angelegt (nur die letzte Ebene, der übergeordnete Ordner muss vorhanden sein).
        /// </summary>
        private static SafeFileHandle OpenFolder(string folder, bool check, bool create)
        {
            SafeFileHandle h = CreateFile(folder, ListAndTraverse | ReadAttributes, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting,
                BackupSemantics, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int code = Marshal.GetLastWin32Error();
                string plain = folder.TrimEnd('\\'), parent = Path.GetDirectoryName(plain);
                // 2 Datei, 3 Pfad nicht gefunden
                if (!create || (code != 2 && code != 3) || string.IsNullOrEmpty(parent)) throw Error(code);
                CreateFolder(parent, Path.GetFileName(plain), check);
                return OpenFolder(folder, check, false); // neu öffnen und prüfen
            }
            if (check && Autostart.IsElevated &&
                !string.Equals(FinalPath(h).TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                h.Dispose();
                throw new IOException(L.F("Der Ordner ist umgeleitet: {0}", folder));
            }
            return h;
        }

        /// <summary>
        /// Ordner relativ zum geöffneten und (als Administrator) geprüften übergeordneten Ordner anlegen (Befund P3, seit 1.111):
        /// Directory.CreateDirectory über den Pfad könnte bei einer Umleitung schon an einem fremden Ort einen Ordner anlegen.
        /// Hat ihn inzwischen jemand angelegt, bleibt er, wie er ist; geprüft wird er danach beim Öffnen.
        /// </summary>
        private static void CreateFolder(string parent, string name, bool check)
        {
            using (SafeFileHandle up = OpenFolder(parent, check, false))
            using (OpenIn(up, name, 0, ShareRead | ShareWrite | ShareDelete, NtOpenIf, DirectoryFile)) { }
        }

        /// <summary>Datei (mit DirectoryFile: Ordner) mit einfachem Namen im geöffneten Ordner öffnen oder anlegen; Verknüpfungen
        /// wird nicht gefolgt.</summary>
        private static SafeFileHandle OpenIn(SafeFileHandle folder, string name, uint access, uint share, uint disposition, uint options)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) throw new ArgumentException(name);
            IntPtr buffer = Marshal.StringToHGlobalUni(name), text = IntPtr.Zero;
            try
            {
                UnicodeString us = new UnicodeString();
                us.Length = us.MaximumLength = (ushort)(name.Length * 2);
                us.Buffer = buffer;
                text = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
                Marshal.StructureToPtr(us, text, false);
                ObjectAttributes oa = new ObjectAttributes();
                oa.Length = Marshal.SizeOf(typeof(ObjectAttributes));
                oa.RootDirectory = folder.DangerousGetHandle();
                oa.ObjectName = text;
                oa.Attributes = 0x40; // OBJ_CASE_INSENSITIVE
                IoStatusBlock io;
                SafeFileHandle h;
                int status = NtCreateFile(out h, access | Synchronize | ReadAttributes, ref oa, out io, IntPtr.Zero, (uint)FileAttributes.Normal,
                    share, disposition, options | SynchronousIo | ((options & DirectoryFile) != 0 ? 0 : NonDirectory) | OpenReparsePoint, IntPtr.Zero, 0);
                GC.KeepAlive(folder);
                if (status < 0) throw Error(RtlNtStatusToDosError(status));
                return h;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                if (text != IntPtr.Zero) Marshal.FreeHGlobal(text);
            }
        }

        /// <summary>Datei vollständig schreiben und in einem Schritt austauschen; bei Fehlern bleibt die bisherige Datei.
        /// Mit replace = false schlägt es fehl, wenn es die Zieldatei schon gibt. check (automatisches Speichern): siehe OpenFolder;
        /// ein fehlender Datenordner wird dann auch angelegt.</summary>
        internal static void WriteBytes(string path, byte[] data, bool replace, bool check)
        {
            string full = Path.GetFullPath(path), name = Path.GetFileName(full);
            using (SafeFileHandle folder = OpenFolder(Path.GetDirectoryName(full), check, check))
            {
                SafeFileHandle h = OpenIn(folder, name + "." + Guid.NewGuid().ToString("N") + ".tmp",
                    GenericRead | GenericWrite | DeleteAccess, 0, NtCreate, WriteThrough);
                using (FileStream fs = new FileStream(h, FileAccess.ReadWrite, 65536))
                {
                    bool done = false;
                    try
                    {
                        fs.Write(data, 0, data.Length);
                        fs.Flush(true);
                        Rename(h, folder, name, replace);
                        done = true;
                    }
                    finally
                    {
                        if (!done) Delete(h); // nur über den eigenen Handle, nie über den Pfad
                    }
                }
            }
        }

        /// <summary>Genau die geöffnete Datei im geprüften Ordner umbenennen (FileRenameInformation mit Ordner-Handle, mit Ersetzen,
        /// wenn replace). Ist das Ziel gerade offen, kurz wiederholen.</summary>
        private static void Rename(SafeFileHandle h, SafeFileHandle folder, string newName, bool replace)
        {
            byte[] name = Encoding.Unicode.GetBytes(newName);
            int rootAt = IntPtr.Size, lengthAt = IntPtr.Size * 2, nameAt = lengthAt + 4; // BOOLEAN (aufgefüllt), HANDLE, ULONG, Name
            byte[] info = new byte[nameAt + name.Length + 8];
            info[0] = (byte)(replace ? 1 : 0);
            byte[] root = IntPtr.Size == 8 ? BitConverter.GetBytes(folder.DangerousGetHandle().ToInt64())
                                           : BitConverter.GetBytes(folder.DangerousGetHandle().ToInt32());
            Buffer.BlockCopy(root, 0, info, rootAt, root.Length);
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length), 0, info, lengthAt, 4);
            Buffer.BlockCopy(name, 0, info, nameAt, name.Length);
            for (int i = 0; ; i++)
            {
                IoStatusBlock io;
                int status = NtSetInformationFile(h, out io, info, info.Length, 10);
                GC.KeepAlive(folder);
                if (status >= 0) return;
                int code = RtlNtStatusToDosError(status);
                // 5 Zugriff verweigert, 32/33 von einem anderen Programm geöffnet
                if (i >= 19 || (code != 5 && code != 32 && code != 33)) throw Error(code);
                Thread.Sleep(50);
            }
        }

        private static bool Delete(SafeFileHandle h)
        {
            return SetFileInformationByHandle(h, 4, new byte[] { 1 }, 1); // FileDispositionInfo
        }

        /// <summary>Datei im selben Ordner umbenennen, ohne eine vorhandene zu ersetzen (automatischer Vorgang, mit Ordnerprüfung).</summary>
        internal static void RenameFile(string path, string newName)
        {
            string full = Path.GetFullPath(path);
            using (SafeFileHandle folder = OpenFolder(Path.GetDirectoryName(full), true, false))
            using (SafeFileHandle h = OpenIn(folder, Path.GetFileName(full), DeleteAccess, ShareRead | ShareWrite | ShareDelete, NtOpen, 0))
                Rename(h, folder, newName, false);
        }

        /// <summary>Datei löschen (automatischer Vorgang, mit Ordnerprüfung); eine Verknüpfung wird selbst gelöscht, nicht ihr Ziel.</summary>
        internal static void DeleteFile(string path)
        {
            string full = Path.GetFullPath(path);
            using (SafeFileHandle folder = OpenFolder(Path.GetDirectoryName(full), true, false))
            using (SafeFileHandle h = OpenIn(folder, Path.GetFileName(full), DeleteAccess, ShareRead | ShareWrite | ShareDelete, NtOpen, 0))
                if (!Delete(h)) throw Error(Marshal.GetLastWin32Error());
        }

        /// <summary>
        /// Zeile an ein Fehlerprotokoll mit festem Namen anhängen (UTF-8). Ist es größer als maxBytes, wird es vorher in oldName
        /// umbenannt (ersetzt das ältere). Ordnerprüfung, Umbenennen und Anhängen laufen über denselben
        /// Ordner-Handle; ein fehlender Datenordner wird vorher angelegt.
        /// Geschrieben wird nur, wenn der Handle wirklich diese Datei zeigt: keine Verknüpfung, kein zweiter Name (Hardlink).
        /// </summary>
        internal static void Append(string path, string text, long maxBytes, string oldName)
        {
            string full = Path.GetFullPath(path), name = Path.GetFileName(full);
            using (SafeFileHandle folder = OpenFolder(Path.GetDirectoryName(full), true, true))
            {
                bool rotate;
                using (FileStream fs = OpenLog(folder, name, full)) rotate = fs.Length > maxBytes;
                if (rotate)
                    try
                    {
                        using (SafeFileHandle h = OpenIn(folder, name, DeleteAccess, ShareRead, NtOpen, 0))
                            Rename(h, folder, oldName, true);
                    }
                    catch (IOException) { } // z. B. gerade in einem Editor geöffnet: weiter anhängen
                using (FileStream fs = OpenLog(folder, name, full))
                {
                    if (fs.Length == 0) fs.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
                    else fs.Seek(0, SeekOrigin.End);
                    byte[] b = new UTF8Encoding(false).GetBytes(text);
                    fs.Write(b, 0, b.Length);
                }
            }
        }

        private static FileStream OpenLog(SafeFileHandle folder, string name, string full)
        {
            SafeFileHandle h = OpenIn(folder, name, GenericRead | GenericWrite, ShareRead, NtOpenIf, 0);
            FileInfoByHandle fi;
            bool ok = GetFileInformationByHandle(h, out fi) && (fi.Attributes & (uint)FileAttributes.ReparsePoint) == 0 && fi.Links == 1;
            if (!ok) { h.Dispose(); throw new IOException(full); }
            return new FileStream(h, FileAccess.ReadWrite, 4096);
        }

        private static string FinalPath(SafeFileHandle h)
        {
            StringBuilder sb = new StringBuilder(2048);
            uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) return "";
            string s = sb.ToString();
            if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + s.Substring(8);
            return s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s.Substring(4) : s;
        }
    }
}