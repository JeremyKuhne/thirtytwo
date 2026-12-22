// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Windows.Support;
using Windows.Wdk.System.Registry;
using Windows.Wdk.System.SystemServices;

namespace Windows.Win32.System.Registry;

/// <summary>
///  Managed helpers for common Windows registry operations.
/// </summary>
public static unsafe partial class Registry
{
    /// <summary>
    ///  Gets the full name of the given <paramref name="key"/>.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This will not work with the "special" root keys such as <see cref="HKEY.HKEY_CLASSES_ROOT"/> as they aren't
    ///   real key handles.
    ///  </para>
    /// </remarks>
    /// <param name="key">Open key handle to query.</param>
    /// <returns>Kernel registry path for <paramref name="key"/>.</returns>
    public static string QueryKeyName(HKEY key)
    {
        // The special root keys aren't actually handles so they don't work with this API (returns ERROR_INVALID_HANDLE).

        if (key == HKEY.HKEY_USERS)
        {
            return @"\REGISTRY\USER";
        }
        else if (key == HKEY.HKEY_LOCAL_MACHINE)
        {
            return @"\REGISTRY\MACHINE";
        }
        else if (key == HKEY.HKEY_CURRENT_USER)
        {
            return @"\REGISTRY\USER\.DEFAULT";
        }
        else if (key == HKEY.HKEY_CLASSES_ROOT)
        {
            return @"\REGISTRY\MACHINE\SOFTWARE\CLASSES";
        }

        using BufferScope<char> buffer = new(stackalloc char[256]);
        while (true) fixed (char* b = buffer)
        {
            uint length;
            uint bufferSizeInBytes = checked((uint)buffer.Length * sizeof(char));
            NTSTATUS status = Wdk.Interop.NtQueryKey(
                key,
                KEY_INFORMATION_CLASS.KeyNameInformation,
                b,
                bufferSizeInBytes,
                &length);

            if (status == NTSTATUS.STATUS_BUFFER_TOO_SMALL || status == NTSTATUS.STATUS_BUFFER_OVERFLOW)
            {
                int requiredCharacterCapacity = checked((int)(((ulong)length + sizeof(char) - 1) / sizeof(char)));
                buffer.EnsureCapacity(requiredCharacterCapacity);
                continue;
            }

            status.ThrowIfFailed();

            KEY_NAME_INFORMATION* nameInfo = (KEY_NAME_INFORMATION*)b;
            int nameLength = checked((int)(nameInfo->NameLength / sizeof(char)));
            return nameInfo->Name.AsSpan(nameLength).ToString();
        }
    }

    /// <summary>
    ///  Open the specified subkey.
    /// </summary>
    /// <param name="key">Parent key handle.</param>
    /// <param name="subKeyName">
    ///  Relative path of the subkey to open, or <see langword="null"/> for the current key.
    /// </param>
    /// <param name="rights">Desired access rights.</param>
    /// <returns>A newly opened key handle owned by the caller.</returns>
    /// <exception cref="Exception">Thrown when <c>RegOpenKeyEx</c> fails.</exception>
    public static HKEY OpenKey(
        HKEY key,
        string? subKeyName,
        REG_SAM_FLAGS rights = REG_SAM_FLAGS.KEY_READ)
    {
        PInvoke.RegOpenKeyEx(key, subKeyName, 0, rights, out HKEY subKey).ThrowIfThirtyTwoFailed();
        return subKey;
    }

    /// <summary>
    ///  Returns true if the given value exists.
    /// </summary>
    /// <param name="key">Key handle that contains the value.</param>
    /// <param name="valueName">Registry value name.</param>
    /// <returns><see langword="true"/> when the value exists.</returns>
    /// <exception cref="Exception">Thrown when the query fails for reasons other than value absence.</exception>
    public static bool QueryValueExists(HKEY key, string valueName)
    {
        fixed (char* c = valueName)
        {
            WIN32_ERROR result = PInvoke.RegQueryValueEx(key, c, null, null, null, null);
            return result switch
            {
                WIN32_ERROR.ERROR_SUCCESS => true,
                WIN32_ERROR.ERROR_FILE_NOT_FOUND => false,
                _ => throw result.GetThirtyTwoException()
            };
        }
    }

    /// <summary>
    ///  Returns the type of the given value, or REG_NONE if it doesn't exist.
    /// </summary>
    /// <param name="key">Key handle that contains the value.</param>
    /// <param name="valueName">Registry value name.</param>
    /// <returns>The value type, or <see cref="REG_VALUE_TYPE.REG_NONE"/> when the value is not present.</returns>
    /// <exception cref="Exception">Thrown when the query fails for reasons other than value absence.</exception>
    public static REG_VALUE_TYPE QueryValueType(HKEY key, string valueName)
    {
        fixed (char* c = valueName)
        {
            REG_VALUE_TYPE valueType = default;
            WIN32_ERROR result = PInvoke.RegQueryValueEx(key, c, null, &valueType, null, null);
            return result switch
            {
                WIN32_ERROR.ERROR_SUCCESS => valueType,
                WIN32_ERROR.ERROR_FILE_NOT_FOUND => REG_VALUE_TYPE.REG_NONE,
                _ => throw result.GetThirtyTwoException(),
            };
        }
    }

    /// <summary>
    ///  Reads a registry value and converts it to an appropriate managed value.
    /// </summary>
    /// <param name="key">Key handle that contains the value.</param>
    /// <param name="valueName">Registry value name.</param>
    /// <returns>
    ///  Converted value, or <see langword="null"/> when the value does not exist.
    ///  String values map to <see cref="string"/>, multi-string values map to <see cref="string"/> arrays,
    ///  integer values map to unsigned integral types, and binary values map to <see cref="byte"/> arrays.
    /// </returns>
    /// <exception cref="NotSupportedException">
    ///  Thrown for registry value types that are not currently mapped.
    /// </exception>
    /// <exception cref="Exception">Thrown when the underlying registry query fails.</exception>
    public static object? QueryValue(HKEY key, string valueName)
    {
        using BufferScope<byte> buffer = new(stackalloc byte[512]);

        fixed (char* n = valueName)
        while (true) fixed (byte* b = buffer)
        {
            REG_VALUE_TYPE valueType = default;

            uint length = (uint)buffer.Length;
            WIN32_ERROR result = PInvoke.RegQueryValueEx(key, n, null, &valueType, b, &length);

            switch (result)
            {
                case WIN32_ERROR.ERROR_SUCCESS:
                    return ReadValue(buffer[..(int)length], valueType);
                case WIN32_ERROR.ERROR_MORE_DATA:
                    // According to the docs, the byteCapacity given back will not be correct for HKEY_PERFORMANCE_DATA
                    length = length > buffer.Length ? length : checked(length + 256);
                    buffer.EnsureCapacity((int)length);
                    break;
                case WIN32_ERROR.ERROR_FILE_NOT_FOUND:
                    return null;
                default:
                    throw result.GetThirtyTwoException();
            }
        }
    }

    /// <summary>
    ///  Gets all value names for the given registry key.
    /// </summary>
    /// <param name="key">Key handle to enumerate.</param>
    /// <returns>Value names in enumeration order.</returns>
    /// <exception cref="Exception">Thrown when a registry enumeration call fails.</exception>
    public static IEnumerable<string> GetValueNames(HKEY key)
    {
        uint valueCount;
        uint maxValueNameLength;
        PInvoke.RegQueryInfoKey(
            key,
            default,
            lpcValues: &valueCount,
            lpcbMaxValueNameLen: &maxValueNameLength).ThrowIfThirtyTwoFailed();

        List<string> names = [];

        // Doesn't include the terminating null.
        maxValueNameLength += 1;

        using BufferScope<char> buffer = maxValueNameLength <= 256
            ? new(stackalloc char[(int)maxValueNameLength]) :
            new((int)maxValueNameLength);

        WIN32_ERROR result = WIN32_ERROR.NO_ERROR;

        while (true) fixed (char* c = buffer)
        {
            uint length = (uint)buffer.Length;
            result = PInvoke.RegEnumValue(key, (uint)names.Count, c, &length, null, null, null, null);

            switch (result)
            {
                case WIN32_ERROR.ERROR_NO_MORE_ITEMS:
                    return names;
                case WIN32_ERROR.ERROR_SUCCESS:
                    names.Add(buffer.Slice(0, (int)length).ToString());
                    break;
                case WIN32_ERROR.ERROR_MORE_DATA:
                    if (key.IsPerfKey())
                    {
                        // Perf keys always report back ERROR_MORE_DATA,
                        // and also do not report the size of the string.
                        names.Add(buffer.AsSpan().SliceAtNull().ToString());
                    }
                    else
                    {
                        // For some reason the name size isn't reported back,
                        // even though it is known. Why would they not do this?
                        buffer.EnsureCapacity(buffer.Length + 100);
                    }

                    break;
                default:
                    throw result.GetThirtyTwoException();
            }
        }
    }

    private static object ReadValue(ReadOnlySpan<byte> buffer, REG_VALUE_TYPE valueType)
    {
        switch (valueType)
        {
            case REG_VALUE_TYPE.REG_SZ:
            case REG_VALUE_TYPE.REG_EXPAND_SZ:
            case REG_VALUE_TYPE.REG_LINK:
                ReadOnlySpan<char> stringCharacters = MemoryMarshal.Cast<byte, char>(buffer);
                if (!stringCharacters.IsEmpty && stringCharacters[^1] == '\0')
                {
                    stringCharacters = stringCharacters[..^1];
                }

                return stringCharacters.ToString();
            case REG_VALUE_TYPE.REG_MULTI_SZ:
                ReadOnlySpan<char> characters = MemoryMarshal.Cast<byte, char>(buffer);
                List<string> values = [];
                foreach (Range range in characters.Split('\0'))
                {
                    ReadOnlySpan<char> value = characters[range];
                    if (value.IsEmpty)
                    {
                        break;
                    }

                    values.Add(value.ToString());
                }

                return values.ToArray();
            case REG_VALUE_TYPE.REG_DWORD_LITTLE_ENDIAN:
                return BinaryPrimitives.ReadUInt32LittleEndian(buffer);
            case REG_VALUE_TYPE.REG_DWORD_BIG_ENDIAN:
                return BinaryPrimitives.ReadUInt32BigEndian(buffer);
            case REG_VALUE_TYPE.REG_QWORD_LITTLE_ENDIAN:
                return BinaryPrimitives.ReadUInt64LittleEndian(buffer);
            case REG_VALUE_TYPE.REG_BINARY:
            // The next three aren't defined yet, so we'll just return them as binary blobs
            case REG_VALUE_TYPE.REG_RESOURCE_LIST:                     // CM_RESOURCE_LIST
            case REG_VALUE_TYPE.REG_FULL_RESOURCE_DESCRIPTOR:          // CM_FULL_RESOURCE_DESCRIPTOR
            case REG_VALUE_TYPE.REG_RESOURCE_REQUIREMENTS_LIST:        // CM_RESOURCE_LIST??
                return buffer.ToArray();
            default:
                throw new NotSupportedException($"No support for {valueType} value types.");
        }
    }
}