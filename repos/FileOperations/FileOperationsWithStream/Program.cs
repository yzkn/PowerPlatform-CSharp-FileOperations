using Newtonsoft.Json.Linq;
using PowerApps.Samples.Messages;
using PowerApps.Samples.Methods;
using System.Security.Cryptography;

namespace PowerApps.Samples
{
    internal class Program
    {
        private const string EntityLogicalName = "ya_myfile";
        private const string EntitySetName = "ya_myfiles";
        private const string PrimaryKeyLogicalName = "ya_myfileid";
        private const string FileColumnLogicalName = "ya_file";

        // 使い方: FileOperationsWithStream [ファイルのパス] [--keep]
        //   --keep: 行とファイルを残す (アプリ「MyFile 確認」で見るとき)
        static async Task<int> Main(string[] args)
        {
            bool keep = args.Contains("--keep");
            string filePath = args.FirstOrDefault(a => !a.StartsWith("--"))
                ?? Path.Combine(AppContext.BaseDirectory, "Files", "25mb.pdf");
            if (!File.Exists(filePath))
            {
                Console.Error.WriteLine($"ファイルがありません: {filePath}");
                return 1;
            }

            // Ctrl+C で、プロセスを終わらせずに取り消す (作った行の片付けまで行う)
            using CancellationTokenSource cancel = new();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };

            try
            {
                using Service service = new(App.InitializeApp());
                await RunAsync(service, filePath, keep, cancel.Token);
                return 0;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                Console.Error.WriteLine("取り消しました。");
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"失敗しました: {(ex is TypeInitializationException { InnerException: { } inner } ? inner : ex).Message}");
                return 1;
            }
        }

        private static async Task RunAsync(Service service, string filePath, bool keep, CancellationToken cancellationToken)
        {
            string fileName = Path.GetFileName(filePath);
            long fileSizeInKb = (new FileInfo(filePath).Length + 1023) / 1024;

            // 列の上限が足りないときだけ広げる (テーブルのカスタマイズの権限が必要)
            int maxSizeInKb = await Utility.GetFileColumnMaxSizeInKb(service, EntityLogicalName, FileColumnLogicalName);
            if (fileSizeInKb > maxSizeInKb && fileSizeInKb <= 100 * 1024)
            {
                await Utility.UpdateFileColumnMaxSizeInKB(service, EntityLogicalName, FileColumnLogicalName, 100 * 1024);
                maxSizeInKb = await Utility.GetFileColumnMaxSizeInKb(service, EntityLogicalName, FileColumnLogicalName);
            }

            EntityReference record = await service.Create(EntitySetName, new JObject { { "ya_name", fileName } });
            Console.WriteLine($"行を作成しました: {record.Path}");
            bool done = false;

            try
            {
                Console.WriteLine($"アップロードします: {filePath} (Ctrl+C で取り消し)");
                await ChunkedFileUploader.UploadAsync(
                    service, record, EntityLogicalName, PrimaryKeyLogicalName, FileColumnLogicalName, filePath,
                    fileColumnMaxSizeInKb: maxSizeInKb,
                    onProgress: p => Console.WriteLine(p.Retry > 0
                        ? $"  再試行 {p.Retry} 回目: {p.Error}"
                        : $"  {p.BytesSent * 100 / p.TotalBytes,3}% ({p.BytesSent:N0} / {p.TotalBytes:N0} バイト)"),
                    cancellationToken: cancellationToken);
                Console.WriteLine("アップロードしました。");

                var download = await service.SendAsync<DownloadFileResponse>(
                    new DownloadFileRequest(record, FileColumnLogicalName), cancellationToken);
                byte[] content = download.File;
                string downloadPath = Path.Combine(Environment.CurrentDirectory, $"downloaded-{fileName}");
                await File.WriteAllBytesAsync(downloadPath, content, cancellationToken);

                using FileStream original = File.OpenRead(filePath);
                using SHA256 sha256 = SHA256.Create();
                byte[] originalHash = await sha256.ComputeHashAsync(original, cancellationToken);
                bool same = originalHash.SequenceEqual(SHA256.HashData(content));
                if (!same) throw new InvalidDataException($"ダウンロードしたファイルの内容が、元のファイルと違います: {downloadPath}");
                Console.WriteLine($"ダウンロードし、元のファイルと同じ内容だと確認しました: {downloadPath}");
                done = true;
            }
            finally
            {
                // 失敗や取り消しのときは、--keep でも行を残さない。片付けは取り消しの対象にしない
                if (keep && done)
                {
                    Console.WriteLine("行とファイルを残しました。アプリ「MyFile 確認」で開けます。");
                }
                else
                {
                    // 行を削除すると、ファイルも削除される
                    await service.Delete(record);
                    Console.WriteLine("行を削除しました。");
                }
            }
        }
    }
}
