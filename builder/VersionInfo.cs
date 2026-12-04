using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace builder
{
    /// <summary>
    /// The seven VERSIONINFO fields the builder can rewrite. Empty strings are written as empty,
    /// which is what a stripped system binary looks like anyway.
    /// </summary>
    internal sealed class FileMetadata
    {
        /// <summary>Task Manager description column.</summary>
        public string FileDescription = string.Empty;

        /// <summary>Product name shown by the file properties sheet.</summary>
        public string ProductName = string.Empty;

        /// <summary>Vendor string.</summary>
        public string CompanyName = string.Empty;

        /// <summary>Copyright line.</summary>
        public string LegalCopyright = string.Empty;

        /// <summary>Original file name recorded in the resource.</summary>
        public string OriginalFilename = string.Empty;

        /// <summary>Four-part file version, also written into the fixed info block.</summary>
        public string FileVersion = string.Empty;

        /// <summary>Four-part product version, also written into the fixed info block.</summary>
        public string ProductVersion = string.Empty;

        /// <summary>True when every field is still empty, so the caller can skip the rewrite.</summary>
        public bool IsEmpty
        {
            get
            {
                return string.IsNullOrEmpty(FileDescription) && string.IsNullOrEmpty(ProductName) &&
                    string.IsNullOrEmpty(CompanyName) && string.IsNullOrEmpty(LegalCopyright) &&
                    string.IsNullOrEmpty(OriginalFilename) && string.IsNullOrEmpty(FileVersion) &&
                    string.IsNullOrEmpty(ProductVersion);
            }
        }
    }

    /// <summary>
    /// Replaces the PE <c>RT_VERSION</c> resource of a compiled payload through the Win32 resource
    /// API. The resource itself is a <c>VS_VERSIONINFO</c> tree, which this class serialises; no PE
    /// header parsing is involved, because <c>BeginUpdateResource</c> rebuilds the resource section
    /// and leaves the rest of the image untouched.
    /// </summary>
    internal static class VersionInfo
    {
        /// <summary><c>RT_VERSION</c>: the resource type Windows reads for the properties sheet.</summary>
        private const ushort ResourceType = 16;

        /// <summary>Resource id of the version block. 1 is what the C# compiler emits.</summary>
        private const int ResourceName = 1;

        /// <summary>Codepage 1200 (UTF-16), the only codepage a managed build uses.</summary>
        private const ushort Codepage = 0x04B0;

        /// <summary>Length of a <c>VS_FIXEDFILEINFO</c> block, which never changes.</summary>
        private const ushort FixedInfoLength = 52;

        /// <summary>Loads the image as data only, so no code runs and no locks are taken.</summary>
        private const uint LoadAsDataFile = 0x00000002;

        /// <summary>Maps the image resource section instead of the file.</summary>
        private const uint LoadAsImageResource = 0x00000020;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr BeginUpdateResource(string fileName,
            [MarshalAs(UnmanagedType.Bool)] bool deleteExisting);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language,
            byte[] data, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EndUpdateResource(IntPtr update, [MarshalAs(UnmanagedType.Bool)] bool discard);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumResourceLanguages(IntPtr module, IntPtr type, IntPtr name,
            EnumResourceLanguage callback, IntPtr parameter);

        /// <summary>Callback shape for <c>EnumResourceLanguages</c>.</summary>
        private delegate bool EnumResourceLanguage(IntPtr module, IntPtr type, IntPtr name, ushort language,
            IntPtr parameter);

        /// <summary>
        /// Rewrites the version resource in place. The file must not be running or memory mapped;
        /// the caller works on a temporary copy for that reason.
        /// </summary>
        public static void Apply(string path, FileMetadata metadata)
        {
            if (metadata == null || metadata.IsEmpty)
            {
                return;
            }
            // A managed build emits one language-neutral block, but a re-signed or re-packed image
            // may carry en-US instead. Replacing the languages that exist avoids leaving the old
            // block in front of the new one, which is what a reader would then show.
            ushort[] languages = Languages(path);
            IntPtr update = BeginUpdateResource(path, false);
            if (update == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "BeginUpdateResource failed for " + path);
            }
            bool written = false;
            try
            {
                foreach (ushort language in languages)
                {
                    byte[] blob = Build(metadata, language);
                    if (!UpdateResource(update, new IntPtr(ResourceType), new IntPtr(ResourceName),
                            language, blob, (uint)blob.Length))
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(),
                            "UpdateResource failed for " + path);
                    }
                }
                written = true;
            }
            finally
            {
                // discard keeps the original bytes when the write above threw
                bool committed = EndUpdateResource(update, !written);
                if (written && !committed)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "EndUpdateResource failed for " + path);
                }
            }
        }

        /// <summary>
        /// Reads the languages of the existing <c>RT_VERSION</c> block. Returns the neutral language
        /// when the image has no block at all, which is what <c>UpdateResource</c> then creates.
        /// </summary>
        private static ushort[] Languages(string path)
        {
            List<ushort> found = new List<ushort>();
            IntPtr module = LoadLibraryEx(path, IntPtr.Zero, LoadAsDataFile | LoadAsImageResource);
            if (module == IntPtr.Zero)
            {
                return new ushort[] { 0 };
            }
            try
            {
                EnumResourceLanguage collect = delegate(IntPtr handle, IntPtr type, IntPtr name,
                    ushort language, IntPtr parameter)
                {
                    if (!found.Contains(language))
                    {
                        found.Add(language);
                    }
                    return true;
                };
                EnumResourceLanguages(module, new IntPtr(ResourceType), new IntPtr(ResourceName),
                    collect, IntPtr.Zero);
            }
            finally
            {
                FreeLibrary(module);
            }
            return found.Count == 0 ? new ushort[] { 0 } : found.ToArray();
        }

        /// <summary>Serialises the whole <c>VS_VERSIONINFO</c> tree for one language block.</summary>
        private static byte[] Build(FileMetadata metadata, ushort language)
        {
            string tableKey = language.ToString("X4") + Codepage.ToString("X4");
            uint translation = ((uint)Codepage << 16) | language;
            List<byte[]> strings = new List<byte[]>
            {
                StringNode("CompanyName", metadata.CompanyName),
                StringNode("FileDescription", metadata.FileDescription),
                StringNode("FileVersion", metadata.FileVersion),
                StringNode("LegalCopyright", metadata.LegalCopyright),
                StringNode("OriginalFilename", metadata.OriginalFilename),
                StringNode("ProductName", metadata.ProductName),
                StringNode("ProductVersion", metadata.ProductVersion)
            };
            byte[] table = Node(0, 1, tableKey, null, strings);
            byte[] stringFileInfo = Node(0, 1, "StringFileInfo", null, new[] { table });

            byte[] translationNode = Node(4, 0, "Translation",
                BitConverter.GetBytes(translation), null);
            byte[] varFileInfo = Node(0, 1, "VarFileInfo", null, new[] { translationNode });

            byte[] fixedInfo = FixedFileInfo(metadata);
            return Node(FixedInfoLength, 0, "VS_VERSION_INFO", fixedInfo,
                new[] { stringFileInfo, varFileInfo });
        }

        /// <summary>One <c>String</c> entry: value length counts UTF-16 characters including the null.</summary>
        private static byte[] StringNode(string key, string value)
        {
            string text = value ?? string.Empty;
            byte[] payload = Encoding.Unicode.GetBytes(text + "\0");
            return Node((ushort)(payload.Length / 2), 1, key, payload, null);
        }

        /// <summary>
        /// Builds one version-info node. Lengths are back-patched after the children are laid out,
        /// because a node cannot know its size until every child is serialised.
        /// </summary>
        private static byte[] Node(ushort valueLength, ushort type, string key, byte[] payload,
            IList<byte[]> children)
        {
            byte[] keyBytes = Encoding.Unicode.GetBytes(key + "\0");
            int offset = Align(6 + keyBytes.Length);
            int payloadSize = payload == null ? 0 : payload.Length;
            int childrenSize = 0;
            if (children != null)
            {
                foreach (byte[] child in children)
                {
                    childrenSize += child.Length;
                }
            }
            int total = offset + payloadSize;
            if (childrenSize > 0)
            {
                total = Align(total) + childrenSize;
            }
            total = Align(total);

            byte[] buffer = new byte[total];
            WriteUInt16(buffer, 0, (ushort)total);
            WriteUInt16(buffer, 2, valueLength);
            WriteUInt16(buffer, 4, type);
            Buffer.BlockCopy(keyBytes, 0, buffer, 6, keyBytes.Length);
            if (payloadSize > 0)
            {
                Buffer.BlockCopy(payload, 0, buffer, offset, payloadSize);
                offset += payloadSize;
            }
            if (childrenSize > 0)
            {
                offset = Align(offset);
                foreach (byte[] child in children)
                {
                    Buffer.BlockCopy(child, 0, buffer, offset, child.Length);
                    offset += child.Length;
                }
            }
            return buffer;
        }

        /// <summary>
        /// The fixed block Windows reads for the numeric version, file type and OS. Both version
        /// pairs come from the same strings the operator can edit, so the sheet and the binary agree.
        /// </summary>
        private static byte[] FixedFileInfo(FileMetadata metadata)
        {
            byte[] block = new byte[FixedInfoLength];
            WriteUInt32(block, 0, 0xFEEF04BD); // VS_FFI_SIGNATURE
            WriteUInt32(block, 4, 0x00010000); // VS_FFI_STRUCVERSION
            uint fileMs;
            uint fileLs;
            SplitVersion(metadata.FileVersion, out fileMs, out fileLs);
            WriteUInt32(block, 8, fileMs);
            WriteUInt32(block, 12, fileLs);
            uint productMs;
            uint productLs;
            SplitVersion(metadata.ProductVersion, out productMs, out productLs);
            WriteUInt32(block, 16, productMs);
            WriteUInt32(block, 20, productLs);
            WriteUInt32(block, 24, 0x3F); // VS_FFI_FILEFLAGSMASK
            WriteUInt32(block, 28, 0);    // no debug, prerelease or patched flags
            WriteUInt32(block, 32, 0x00040004); // VOS_NT_WINDOWS32
            WriteUInt32(block, 36, 1);    // VFT_APP
            WriteUInt32(block, 40, 0);    // no subtype
            WriteUInt32(block, 44, 0);    // no file date
            WriteUInt32(block, 48, 0);
            return block;
        }

        /// <summary>
        /// Splits "major.minor.build.revision" into the two DWORDs the fixed block wants. Anything
        /// unparsable becomes 0, so a typo in the UI produces version 0.0.0.0 instead of an exception.
        /// </summary>
        private static void SplitVersion(string version, out uint ms, out uint ls)
        {
            ms = 0;
            ls = 0;
            if (string.IsNullOrEmpty(version))
            {
                return;
            }
            string[] parts = version.Split('.');
            uint[] values = new uint[4];
            for (int index = 0; index < parts.Length && index < values.Length; index++)
            {
                uint parsed;
                if (uint.TryParse(parts[index].Trim(), out parsed) && parsed <= 0xFFFF)
                {
                    values[index] = parsed;
                }
            }
            ms = (values[0] << 16) | values[1];
            ls = (values[2] << 16) | values[3];
        }

        /// <summary>Rounds a length up to the DWORD boundary the format requires.</summary>
        private static int Align(int length)
        {
            return (length + 3) & ~3;
        }

        /// <summary>Little-endian 16-bit write, kept explicit so the blob stays host-independent.</summary>
        private static void WriteUInt16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        /// <summary>Little-endian 32-bit write.</summary>
        private static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }
    }
}
