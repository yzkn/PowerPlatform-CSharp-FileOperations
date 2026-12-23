using PowerApps.Samples.Messages;
using System.Net;
using System.Text;

namespace PowerApps.Samples
{
    /// <summary>アップロードの進み</summary>
    /// <param name="BytesSent">送り終えたバイト数</param>
    /// <param name="TotalBytes">ファイルのバイト数</param>
    /// <param name="Retry">いまのブロックの再試行の回数 (0 なら再試行ではない)</param>
    /// <param name="Error">再試行の理由</param>
    public record UploadProgress(long BytesSent, long TotalBytes, int Retry = 0, string? Error = null);

    /// <summary>
    /// ファイル列に、ファイルをブロックに分けて送る。失敗したブロックだけを送り直す。
    /// 最後に確定 (CommitFileBlocksUpload) するまで列の値は変わらないので、途中で取り消しても、前のファイルはそのまま残る
    /// </summary>
    public static class ChunkedFileUploader
    {
        /// <summary>1 ブロックの大きさ。Dataverse の上限の 4 MB</summary>
        public const int BlockSize = 4 * 1024 * 1024;

        /// <param name="maxAttempts">1 ブロックを送る回数の上限 (最初の 1 回を含む)。1 回ごとに、Service の再試行 (Config.MaxRetries) も働く</param>
        public static async Task UploadAsync(
            Service service,
            EntityReference record,
            string entityLogicalName,
            string primaryKeyLogicalName,
            string fileColumnLogicalName,
            string filePath,
            int? fileColumnMaxSizeInKb = null,
            int maxAttempts = 3,
            Func<int, TimeSpan>? retryDelay = null,
            Action<UploadProgress>? onProgress = null,
            CancellationToken cancellationToken = default)
        {
            if (record.Id is not Guid id) throw new ArgumentException("行の ID が必要です。", nameof(record));
            if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
            retryDelay ??= attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt));

            string fileName = Path.GetFileName(filePath);
            await using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            long total = stream.Length;
            if (total == 0) throw new InvalidOperationException("空のファイルは送れません。");
            if (fileColumnMaxSizeInKb.HasValue && total > fileColumnMaxSizeInKb.Value * 1024L)
            {
                throw new InvalidOperationException($"ファイル ({total:N0} バイト) が、列の上限 ({fileColumnMaxSizeInKb.Value:N0} KB) を超えています。");
            }

            var session = await service.SendAsync<InitializeFileBlocksUploadResponse>(
                new InitializeFileBlocksUploadRequest(entityLogicalName, primaryKeyLogicalName, id, fileColumnLogicalName, fileName),
                cancellationToken);
            string token = session.FileContinuationToken;

            List<string> blockIds = new();
            byte[] buffer = new byte[BlockSize];
            long sent = 0;
            onProgress?.Invoke(new UploadProgress(0, total));

            while (sent < total)
            {
                int length = await ReadBlockAsync(stream, buffer, cancellationToken);
                if (length == 0) throw new EndOfStreamException("送っている間に、ファイルが短くなりました。");
                byte[] block = buffer.AsSpan(0, length).ToArray();
                // ブロックの ID は、1 つのファイルの中で同じ長さの Base64 にする
                string blockId = Convert.ToBase64String(Encoding.UTF8.GetBytes(blockIds.Count.ToString("D8")));

                for (int attempt = 1; ; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        // 送った要求は使い回せないので、毎回作る。ID が同じなので、重ねて送っても 1 つのブロックになる
                        await service.SendAsync(new UploadBlockRequest(blockId, block, token), cancellationToken);
                        break;
                    }
                    catch (Exception ex) when (attempt < maxAttempts && IsTransient(ex, cancellationToken))
                    {
                        onProgress?.Invoke(new UploadProgress(sent, total, attempt, ex.Message));
                        await Task.Delay(retryDelay(attempt), cancellationToken);
                    }
                }

                blockIds.Add(blockId);
                sent += length;
                onProgress?.Invoke(new UploadProgress(sent, total));
            }

            await service.SendAsync(
                new CommitFileBlocksUploadRequest(fileName, "application/octet-stream", blockIds, token),
                cancellationToken);
        }

        // 送り直せば成功する見込みのある失敗か。権限の不足や、要求の誤り (400 番台) は送り直さない
        private static bool IsTransient(Exception ex, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested) return false;
            return ex switch
            {
                HttpRequestException => true,
                TaskCanceledException => true, // 利用者の取り消しでなければ、時間切れ
                ServiceException s => s.HttpStatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)s.HttpStatusCode >= 500,
                _ => false
            };
        }

        private static async Task<int> ReadBlockAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
        {
            int filled = 0;
            while (filled < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken);
                if (read == 0) break;
                filled += read;
            }
            return filled;
        }
    }
}
