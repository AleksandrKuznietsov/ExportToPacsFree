using System.Net.Sockets;
using FellowOakDicom.Network;

namespace ExportToPacsFree;

// Понятное описание ошибок сети и отказов сервера
public static class DicomErrors
{
    public static SendResult Describe(Exception exception, PacsServer server)
    {
        if (exception is AggregateException aggregate)
            exception = aggregate.Flatten().InnerExceptions[0];
        exception = exception.GetBaseException();

        return exception switch
        {
            DicomAssociationRejectedException e => new(false, $"Association rejected: {DescribeReject(e.RejectReason, server)}",
                $"A-ASSOCIATE-RJ: result {e.RejectResult}, source {e.RejectSource}, reason {e.RejectReason}"),
            DicomAssociationAbortedException e => new(false, "Association aborted by the server",
                $"A-ABORT: source {e.AbortSource}, reason {e.AbortReason}"),
            DicomAssociationRequestTimedOutException => new(false, "The server is connected but does not answer the association request",
                "Check that this port is used by a DICOM service"),
            DicomRequestTimedOutException => new(false, "The server did not answer the request in time"),
            ConnectionClosedPrematurelyException => new(false, "Connection closed by the server",
                "Check that this port is used by a DICOM service"),
            DicomNetworkException e => new(false, $"DICOM protocol error: {e.Message}",
                "Check that this port is used by a DICOM service"),
            TimeoutException => new(false, $"No answer from {server.Host}:{server.Port}",
                "Check the address, the network and the firewall"),
            SocketException e => new(false, DescribeSocket(e.SocketErrorCode, server), $"{e.SocketErrorCode}: {e.Message}"),
            IOException e when e is not FileNotFoundException and not DirectoryNotFoundException => new(false, "Connection lost", e.Message),
            _ => new(false, exception.Message)
        };
    }

    private static string DescribeReject(DicomRejectReason reason, PacsServer server) => reason switch
    {
        DicomRejectReason.CalledAENotRecognized => $"PACS AE Title '{server.RemoteAet}' is unknown to the server",
        DicomRejectReason.CallingAENotRecognized => $"Local AE Title '{server.LocalAet}' is not allowed on the server",
        DicomRejectReason.ApplicationContextNotSupported => "application context is not supported",
        DicomRejectReason.ProtocolVersionNotSupported => "protocol version is not supported",
        DicomRejectReason.TemporaryCongestion => "the server is overloaded, try again later",
        DicomRejectReason.LocalLimitExceeded => "too many connections to the server, try again later",
        _ => "no reason given"
    };

    private static string DescribeSocket(SocketError error, PacsServer server) => error switch
    {
        SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => $"Host '{server.Host}' not found",
        SocketError.ConnectionRefused => $"Connection refused: port {server.Port} is closed",
        SocketError.TimedOut => $"No answer from {server.Host}:{server.Port}",
        SocketError.ConnectionReset or SocketError.ConnectionAborted => "Connection reset by the server",
        SocketError.NetworkUnreachable or SocketError.NetworkDown => "Network is unreachable",
        SocketError.HostUnreachable or SocketError.HostDown => $"Host {server.Host} is unreachable",
        _ => $"Network error: {error}"
    };
}
