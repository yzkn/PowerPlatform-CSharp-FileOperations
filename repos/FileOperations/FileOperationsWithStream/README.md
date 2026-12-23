# FileOperationsWithStream

ファイルをブロックに分けてファイル列に送り、ダウンロードして内容を比べるプログラムです。準備と実行の方法は、[リポジトリの README](../../../README.md) を参照してください。

| 操作 | 使う要求 |
|---|---|
| アップロードの開始 | [InitializeFileBlocksUploadRequest](../../WebAPIService/Messages/InitializeFileBlocksUploadRequest.cs) |
| ブロックの送信 | [UploadBlockRequest](../../WebAPIService/Messages/UploadBlockRequest.cs) |
| アップロードの確定 | [CommitFileBlocksUploadRequest](../../WebAPIService/Messages/CommitFileBlocksUploadRequest.cs) |
| ダウンロード | [DownloadFileRequest](../../WebAPIService/Messages/DownloadFileRequest.cs) |

ファイルを 1 回の要求で送る [UploadFileRequest](../../WebAPIService/Messages/UploadFileRequest.cs) も使えますが、128 MB 未満のファイルに限られ、途中で失敗すると最初から送り直しになります。
