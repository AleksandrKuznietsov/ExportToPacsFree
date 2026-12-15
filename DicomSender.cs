using System.Diagnostics;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;

namespace ExportToPacsFree;

public record PacsServer(string LocalAet, string RemoteAet, string Host, int Port);

// Message - краткий итог для окна, Details - подробности для лога
public record SendResult(bool Success, string Message, string Details = "");

// Проверка связи с сервером и отправка файлов
public static class DicomSender
{
    public static Task<SendResult> EchoAsync(PacsServer server)
    {
        var tcs = new TaskCompletionSource<DicomStatus>();
        var request = new DicomCEchoRequest();
        request.OnResponseReceived += (_, response) => tcs.TrySetResult(response.Status);
        return ExecuteAsync(server, request, tcs);
    }

    public static Task<SendResult> StoreAsync(PacsServer server, string path)
    {
        var tcs = new TaskCompletionSource<DicomStatus>();
        DicomCStoreRequest request;
        try { request = new DicomCStoreRequest(path); }
        catch (Exception ex) { return Task.FromResult(new SendResult(false, ex.Message)); }
        request.OnResponseReceived += (_, response) => tcs.TrySetResult(response.Status);
        return ExecuteAsync(server, request, tcs);
    }

    private static async Task<SendResult> ExecuteAsync(
        PacsServer server, DicomRequest request, TaskCompletionSource<DicomStatus> tcs)
    {
        var time = Stopwatch.StartNew();
        try
        {
            var client = DicomClientFactory.Create(server.Host, server.Port, false, server.LocalAet, server.RemoteAet);
            client.ClientOptions.ConnectionTimeoutInMs = 10_000;     // по умолчанию таймаута нет
            client.ClientOptions.AssociationLingerTimeoutInMs = 0;   // не ждать 50 мс после каждого файла
            client.ServiceOptions.RequestTimeout = TimeSpan.FromSeconds(60);

            // Сервер принял соединение, но может не поддерживать тип или формат файла.
            // Тогда прерываем отправку до передачи файла
            using var cancellation = new CancellationTokenSource();
            string? unsupported = null;
            var details = "";
            client.AssociationAccepted += (_, e) =>
            {
                details = DescribeAssociation(e.Association);
                unsupported = FindUnsupported(request, e.Association);
                if (unsupported != null) cancellation.Cancel();
            };

            await client.AddRequestAsync(request);
            await client.SendAsync(cancellation.Token);

            if (unsupported != null)
                return new SendResult(false, unsupported, details);
            if (!tcs.Task.IsCompleted)
                return new SendResult(false, "No response from server", details);

            var status = await tcs.Task;
            // Warning (B000, B006, B007) означает, что файл сохранён, но с замечанием
            var ok = status.State is DicomState.Success or DicomState.Warning;
            return new SendResult(ok, status.ToString(), $"{details}\nResponse time: {time.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            return DicomErrors.Describe(ex, server);
        }
    }

    private static string DescribeAssociation(DicomAssociation association) =>
        $"Server: {association.RemoteImplementationVersion?.Trim()} ({association.RemoteImplementationClassUID?.UID})\n" +
        $"Max PDU length: {association.MaximumPDULength}";

    // Возвращает причину, по которой сервер не сможет принять запрос, или null
    private static string? FindUnsupported(DicomRequest request, DicomAssociation association)
    {
        var accepted = association.PresentationContexts
            .Where(c => c.Result == DicomPresentationContextResult.Accept).ToList();
        if (accepted.Count == 0)
            return $"Server does not support {request.SOPClassUID.Name}";

        // Если сервер не принимает формат сжатия файла, а распаковать его fo-dicom не умеет,
        // библиотека молча отправляет файл без изображения
        var format = (request as DicomCStoreRequest)?.TransferSyntax;
        if (format != null && !CanDecompress(format) && accepted.All(c => c.AcceptedTransferSyntax != format))
            return $"Server does not accept the file format: {format.UID.Name}";
        return null;
    }

    private static bool CanDecompress(DicomTransferSyntax format) =>
        !format.IsEncapsulated
        || new DefaultTranscoderManager().CanTranscode(format, DicomTransferSyntax.ImplicitVRLittleEndian);
}
