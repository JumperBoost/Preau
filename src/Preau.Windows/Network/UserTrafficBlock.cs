using System.Runtime.InteropServices;
using System.Security.AccessControl;

namespace Preau.Windows.Network;

/// <summary>
/// Interdit tout trafic réseau aux programmes du compte de contrôle, dans les deux sens, sauf à l'intérieur du PC.
/// Les filtres vivent dans une session « dynamique » de Windows : ils disparaissent seuls si Préau s'arrête.
/// </summary>
public sealed unsafe partial class UserTrafficBlock : IDisposable
{
    private const uint DynamicSession = 1;
    private const uint ActionBlock = 0x1001;
    private const uint SecurityDescriptorType = 14;
    private const uint UInt32Type = 3;
    private const uint UInt8Type = 1;
    private const uint MatchEqual = 0;
    private const uint MatchFlagsNoneSet = 8;
    private const uint LoopbackFlag = 1;

    private static readonly Guid UserCondition = new("af043a0a-b34d-4f86-979c-c90371af6e66");
    private static readonly Guid FlagsCondition = new("632ce23b-5167-435c-86d7-e903684aa80c");
    private static readonly Guid[] Layers =
    [
        new("c38d57d1-05a7-4c33-904f-7fbceee60e82"), // Connexions sortantes, IPv4
        new("4a72393b-319f-44bc-84c3-ba54dcb3b6b4"), // Connexions sortantes, IPv6
        new("e1cd9fe7-f4b5-4273-96c0-592e487b8650"), // Connexions entrantes, IPv4
        new("a3b42c97-9f04-4672-b87e-cee9c483257f"), // Connexions entrantes, IPv6
    ];

    private nint _engine;

    public UserTrafficBlock(string sid)
    {
        RawSecurityDescriptor descriptor = new($"O:SYG:SYD:(A;;CC;;;{sid})");
        byte[] binary = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(binary, 0);
        fixed (char* name = "Préau", description = "Coupe Internet pour le compte de contrôle")
        fixed (byte* descriptorPointer = binary)
        {
            DisplayData display = new() { Name = name, Description = description };
            Session session = new() { Display = display, Flags = DynamicSession };
            WindowsError.ThrowIfError(FwpmEngineOpen0(null, 10, 0, &session, out _engine), "Accès au filtre réseau de Windows");
            try
            {
                SubLayer subLayer = new() { Key = Guid.NewGuid(), Display = display, Weight = 0xFFFF };
                WindowsError.ThrowIfError(FwpmSubLayerAdd0(_engine, &subLayer, 0), "Création du filtre réseau");

                Blob blob = new() { Size = (uint)binary.Length, Data = descriptorPointer };
                Condition* conditions = stackalloc Condition[2];
                conditions[0] = new Condition
                {
                    Field = UserCondition,
                    Match = MatchEqual,
                    Value = new Value { Type = SecurityDescriptorType, Data = (ulong)&blob },
                };
                conditions[1] = new Condition
                {
                    Field = FlagsCondition,
                    Match = MatchFlagsNoneSet,
                    Value = new Value { Type = UInt32Type, Data = LoopbackFlag },
                };
                foreach (Guid layer in Layers)
                {
                    Filter filter = new()
                    {
                        Key = Guid.NewGuid(),
                        Display = display,
                        Layer = layer,
                        SubLayer = subLayer.Key,
                        Weight = new Value { Type = UInt8Type, Data = 15 },
                        ConditionCount = 2,
                        Conditions = conditions,
                        ActionType = ActionBlock,
                    };
                    WindowsError.ThrowIfError(FwpmFilterAdd0(_engine, &filter, 0, null), "Ajout au filtre réseau");
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }
    }

    public void Dispose()
    {
        if (_engine != 0)
        {
            _ = FwpmEngineClose0(_engine);
            _engine = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayData
    {
        public char* Name;
        public char* Description;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public uint Size;
        public byte* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Value
    {
        public uint Type;
        public ulong Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Session
    {
        public Guid Key;
        public DisplayData Display;
        public uint Flags;
        public uint Timeout;
        public uint ProcessId;
        public void* Sid;
        public char* UserName;
        public int KernelMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SubLayer
    {
        public Guid Key;
        public DisplayData Display;
        public uint Flags;
        public Guid* Provider;
        public Blob ProviderData;
        public ushort Weight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Condition
    {
        public Guid Field;
        public uint Match;
        public Value Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Filter
    {
        public Guid Key;
        public DisplayData Display;
        public uint Flags;
        public Guid* Provider;
        public Blob ProviderData;
        public Guid Layer;
        public Guid SubLayer;
        public Value Weight;
        public uint ConditionCount;
        public Condition* Conditions;
        public uint ActionType;
        public Guid ActionFilter;
        public ContextKey Context;
        public Guid* Reserved;
        public ulong Id;
        public Value EffectiveWeight;
    }

    /// <summary>Union de 16 octets, alignée comme un entier de 64 bits.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ContextKey
    {
        public ulong First;
        public ulong Second;
    }

    [LibraryImport("fwpuclnt.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint FwpmEngineOpen0(string? server, uint authentication, nint identity, Session* session, out nint engine);

    [LibraryImport("fwpuclnt.dll")]
    private static partial uint FwpmEngineClose0(nint engine);

    [LibraryImport("fwpuclnt.dll")]
    private static partial uint FwpmSubLayerAdd0(nint engine, SubLayer* subLayer, nint security);

    [LibraryImport("fwpuclnt.dll")]
    private static partial uint FwpmFilterAdd0(nint engine, Filter* filter, nint security, ulong* id);
}
