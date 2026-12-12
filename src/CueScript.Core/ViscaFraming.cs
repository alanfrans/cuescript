namespace CueScript;

/// <summary>
/// Sony VISCA-over-IP header. Eight bytes: payload type 01 00, big-endian payload length, big-endian sequence number.
/// Raw TCP carries the VISCA payload with no header.
/// </summary>
public static class ViscaFraming
{
    public const int HeaderLength = 8;

    public static byte[] FrameUdp(ReadOnlySpan<byte> payload, uint sequence)
    {
        if (payload.Length == 0)
        {
            throw new InvalidOperationException("VISCA payload is empty.");
        }

        if (payload.Length > ushort.MaxValue)
        {
            throw new InvalidOperationException("VISCA payload is longer than the Sony header length field allows.");
        }

        var packet = new byte[HeaderLength + payload.Length];
        packet[0] = 0x01;
        packet[1] = 0x00;
        packet[2] = (byte)(payload.Length >> 8);
        packet[3] = (byte)payload.Length;
        packet[4] = (byte)(sequence >> 24);
        packet[5] = (byte)(sequence >> 16);
        packet[6] = (byte)(sequence >> 8);
        packet[7] = (byte)sequence;
        payload.CopyTo(packet.AsSpan(HeaderLength));
        return packet;
    }

    public static byte[] OnWire(string? transport, byte[] payload, uint sequence) =>
        string.Equals(transport, "udp-sony", StringComparison.Ordinal)
            ? FrameUdp(payload, sequence)
            : payload;
}
