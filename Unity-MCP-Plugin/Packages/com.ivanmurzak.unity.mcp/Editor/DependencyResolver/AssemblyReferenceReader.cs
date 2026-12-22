/*
+------------------------------------------------------------------+
|  Author: Ivan Murzak (https://github.com/IvanMurzak)             |
|  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    |
|  Copyright (c) 2025 Ivan Murzak                                  |
|  Licensed under the Apache License, Version 2.0.                 |
|  See the LICENSE file in the project root for more information.   |
+------------------------------------------------------------------+
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Reads the names of the assemblies a managed DLL references (its ECMA-335 <c>AssemblyRef</c> table) without
    /// loading it. This assembly must compile with no dependency (see <see cref="NuGetDependencyResolver"/>), and the
    /// Editor runtimes differ (Mono up to Unity 6, CoreCLR from Unity 7), so neither System.Reflection.Metadata nor
    /// Mono.Cecil can be referenced, and loading a DLL into the Editor domain would load a duplicate of an assembly the
    /// Editor already has. It seeks to the tables it needs, so a large DLL is not read whole.
    /// </summary>
    static class AssemblyReferenceReader
    {
        const int AssemblyRefTable = 0x23;

        /// <summary>
        /// The referenced assembly names, or <c>null</c> when <paramref name="path"/> is not a managed assembly (a native
        /// plugin) or cannot be read.
        /// </summary>
        public static IReadOnlyList<string>? TryRead(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new BinaryReader(stream);
                return Read(reader);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                                       || ex is NotSupportedException || ex is InvalidDataException)
            {
                return null;
            }
        }

        static IReadOnlyList<string>? Read(BinaryReader r)
        {
            var s = r.BaseStream;
            if (s.Length < 0x40 || r.ReadUInt16() != 0x5A4D) // "MZ"
                return null;
            s.Position = 0x3C;
            var pe = r.ReadInt32();
            if (pe <= 0 || pe > s.Length - 24)
                return null;
            s.Position = pe;
            if (r.ReadUInt32() != 0x00004550) // "PE\0\0"
                return null;
            s.Position += 2;
            var sectionCount = r.ReadUInt16();
            s.Position += 12;
            var optionalSize = r.ReadUInt16();
            s.Position += 2;
            var optional = s.Position;
            var magic = r.ReadUInt16();
            var directories = optional + (magic == 0x20B ? 112 : 96);
            var cliDirectory = directories + 14 * 8;
            if (cliDirectory + 8 > optional + optionalSize)
                return null;
            s.Position = cliDirectory;
            var cliRva = r.ReadUInt32();
            if (cliRva == 0)
                return null; // native image: no CLI header

            var sections = new (uint Va, uint Size, uint Raw)[sectionCount];
            s.Position = optional + optionalSize;
            for (var i = 0; i < sectionCount; i++)
            {
                s.Position += 8;
                var virtualSize = r.ReadUInt32();
                var va = r.ReadUInt32();
                var rawSize = r.ReadUInt32();
                var raw = r.ReadUInt32();
                sections[i] = (va, Math.Max(virtualSize, rawSize), raw);
                s.Position += 16;
            }

            long Offset(uint rva)
            {
                foreach (var section in sections)
                    if (rva >= section.Va && rva < section.Va + section.Size)
                        return rva - section.Va + section.Raw;
                throw new InvalidDataException("RVA outside every section");
            }

            s.Position = Offset(cliRva) + 8;
            var metadata = Offset(r.ReadUInt32());
            s.Position = metadata;
            if (r.ReadUInt32() != 0x424A5342) // "BSJB"
                return null;
            s.Position += 8;
            var versionLength = r.ReadInt32();
            s.Position += versionLength + 2;
            var streamCount = r.ReadUInt16();
            long tables = -1, strings = -1;
            for (var i = 0; i < streamCount; i++)
            {
                var offset = r.ReadUInt32();
                r.ReadUInt32();
                var name = ReadAligned(r);
                if (name == "#~" || name == "#-")
                    tables = metadata + offset;
                else if (name == "#Strings")
                    strings = metadata + offset;
            }
            if (tables < 0 || strings < 0)
                return null;

            s.Position = tables + 6;
            var heapSizes = r.ReadByte();
            s.Position += 1;
            var valid = r.ReadUInt64();
            s.Position += 8;
            var rows = new int[64];
            for (var t = 0; t < 64; t++)
                if ((valid & (1UL << t)) != 0)
                    rows[t] = r.ReadInt32();
            if ((heapSizes & 0x40) != 0)
                s.Position += 4; // extra data of an uncompressed (#-) table stream

            var layout = new Layout(rows, heapSizes);
            long position = s.Position;
            for (var t = 0; t < AssemblyRefTable; t++)
                position += (long)rows[t] * layout.RowSize(t);

            var names = new List<string>(); // no capacity: the count is unvalidated
            var rowSize = layout.RowSize(AssemblyRefTable);
            for (var i = 0; i < rows[AssemblyRefTable]; i++)
            {
                s.Position = position + (long)i * rowSize + 12 + layout.Blob; // version (8) + flags (4) + public key (blob)
                var nameIndex = layout.Str == 4 ? r.ReadUInt32() : r.ReadUInt16();
                names.Add(ReadString(r, strings + nameIndex));
            }
            return names;
        }

        /// <summary>A stream name: null-terminated, padded to a 4-byte boundary.</summary>
        static string ReadAligned(BinaryReader r)
        {
            var name = ReadNullTerminated(r);
            var read = Encoding.UTF8.GetByteCount(name) + 1;
            r.BaseStream.Position += (4 - read % 4) % 4;
            return name;
        }

        static string ReadString(BinaryReader r, long at)
        {
            r.BaseStream.Position = at;
            return ReadNullTerminated(r);
        }

        static string ReadNullTerminated(BinaryReader r)
        {
            var bytes = new List<byte>();
            byte b;
            while ((b = r.ReadByte()) != 0)
                bytes.Add(b);
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        /// <summary>Row sizes of the metadata tables (ECMA-335 II.22), which depend on the row counts and heap sizes.</summary>
        sealed class Layout
        {
            readonly int[] rows;
            public readonly int Str, Guid, Blob;

            public Layout(int[] rows, byte heapSizes)
            {
                this.rows = rows;
                Str = (heapSizes & 0x01) != 0 ? 4 : 2;
                Guid = (heapSizes & 0x02) != 0 ? 4 : 2;
                Blob = (heapSizes & 0x04) != 0 ? 4 : 2;
            }

            int Index(int table) => rows[table] < 0x10000 ? 2 : 4;

            int Coded(int tagBits, params int[] tables)
            {
                var max = 0;
                foreach (var table in tables)
                    max = Math.Max(max, rows[table]);
                return max < (1 << (16 - tagBits)) ? 2 : 4;
            }

            int TypeDefOrRef => Coded(2, 2, 1, 27);
            int HasConstant => Coded(2, 4, 8, 23);
            int HasCustomAttribute => Coded(5, 6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43);
            int HasFieldMarshal => Coded(1, 4, 8);
            int HasDeclSecurity => Coded(2, 2, 6, 32);
            int MemberRefParent => Coded(3, 2, 1, 26, 6, 27);
            int HasSemantics => Coded(1, 20, 23);
            int MethodDefOrRef => Coded(1, 6, 10);
            int MemberForwarded => Coded(1, 4, 6);
            int CustomAttributeType => Coded(3, 6, 10);
            int ResolutionScope => Coded(2, 0, 26, 35, 1);

            public int RowSize(int table) => table switch
            {
                0x00 => 2 + Str + 3 * Guid,                                        // Module
                0x01 => ResolutionScope + 2 * Str,                                 // TypeRef
                0x02 => 4 + 2 * Str + TypeDefOrRef + Index(0x04) + Index(0x06),    // TypeDef
                0x03 => Index(0x04),                                               // FieldPtr
                0x04 => 2 + Str + Blob,                                            // Field
                0x05 => Index(0x06),                                               // MethodPtr
                0x06 => 8 + Str + Blob + Index(0x08),                              // MethodDef
                0x07 => Index(0x08),                                               // ParamPtr
                0x08 => 4 + Str,                                                   // Param
                0x09 => Index(0x02) + TypeDefOrRef,                                // InterfaceImpl
                0x0A => MemberRefParent + Str + Blob,                              // MemberRef
                0x0B => 2 + HasConstant + Blob,                                    // Constant
                0x0C => HasCustomAttribute + CustomAttributeType + Blob,           // CustomAttribute
                0x0D => HasFieldMarshal + Blob,                                    // FieldMarshal
                0x0E => 2 + HasDeclSecurity + Blob,                                // DeclSecurity
                0x0F => 6 + Index(0x02),                                           // ClassLayout
                0x10 => 4 + Index(0x04),                                           // FieldLayout
                0x11 => Blob,                                                      // StandAloneSig
                0x12 => Index(0x02) + Index(0x14),                                 // EventMap
                0x13 => Index(0x14),                                               // EventPtr
                0x14 => 2 + Str + TypeDefOrRef,                                    // Event
                0x15 => Index(0x02) + Index(0x17),                                 // PropertyMap
                0x16 => Index(0x17),                                               // PropertyPtr
                0x17 => 2 + Str + Blob,                                            // Property
                0x18 => 2 + Index(0x06) + HasSemantics,                            // MethodSemantics
                0x19 => Index(0x02) + 2 * MethodDefOrRef,                          // MethodImpl
                0x1A => Str,                                                       // ModuleRef
                0x1B => Blob,                                                      // TypeSpec
                0x1C => 2 + MemberForwarded + Str + Index(0x1A),                   // ImplMap
                0x1D => 4 + Index(0x04),                                           // FieldRVA
                0x1E => 8,                                                         // EncLog
                0x1F => 4,                                                         // EncMap
                0x20 => 16 + Blob + 2 * Str,                                       // Assembly
                0x21 => 4,                                                         // AssemblyProcessor
                0x22 => 12,                                                        // AssemblyOS
                0x23 => 12 + 2 * Blob + 2 * Str,                                   // AssemblyRef
                _ => throw new InvalidDataException($"No row size for table 0x{table:X2}")
            };
        }
    }
}
