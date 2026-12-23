# PowerPlatform-CSharp-FileOperations

.NETによるDataverseクライアントでファイル操作

Dataverse のファイル列に、大きいファイルをブロックに分けてアップロードする C# のサンプルです。アップロードした結果を確認するモデル駆動型アプリも含みます。

## 構成

| 場所 | 内容 |
|---|---|
| `Solutions/FileOps_1_1_0_0.zip` | テーブル `MyFile` と、アプリ「MyFile 確認」のソリューション (アンマネージド) |
| `Solutions/src/` | 上のソリューションを展開したソース |
| `repos/FileOperations/` | サンプルのプログラム |
| `repos/WebAPIService/` | Dataverse Web API を呼び出す共通のライブラリ (Microsoft の [PowerApps-Samples](https://github.com/microsoft/PowerApps-Samples) がもと) |

## 必要なもの

- .NET SDK 6.0 以降
- Dataverse の環境と、次の権限を持つユーザー
  - `MyFile` テーブルの作成、読み取り、書き込み、削除
  - 列の定義の読み取り
  - 32 MB を超えるファイルを送る場合は、列のサイズの上限を変えるためのカスタマイズの権限 (システム カスタマイザーなど)

## 使い方

### 1. ソリューションをインポートする

`Solutions/FileOps_1_1_0_0.zip` を環境にインポートします。

### 2. 接続先を設定する

接続先は、ユーザーシークレットか環境変数に設定します。どちらもリポジトリの外に保存されます。

ユーザーシークレットに設定する場合:

```powershell
cd repos/FileOperations/FileOperationsWithStream
dotnet user-secrets set Url "https://yourorg.api.crm7.dynamics.com"
```

環境変数に設定する場合は、名前の先頭に `DATAVERSE_` を付けます。

```powershell
$env:DATAVERSE_Url = "https://yourorg.api.crm7.dynamics.com"
```

| 名前 | 必須 | 既定値 | 内容 |
|---|---|---|---|
| `Url` | はい | (なし) | 環境の Web API の URL |
| `UserPrincipalName` | いいえ | (なし) | ユーザー名。`Password` と一緒に設定したときだけ使う |
| `Password` | いいえ | (なし) | パスワード。設定しなければ、ブラウザーを開いてサインインする |
| `ClientId` | いいえ | Microsoft のサンプル用の公開クライアント | Microsoft Entra ID のアプリの ID。本番では自分のアプリの登録に変える |
| `RedirectUri` | いいえ | `http://localhost` | アプリの登録のリダイレクト URI |
| `Authority` | いいえ | `https://login.microsoftonline.com/organizations` | サインインの認証局 |
| `MaxRetries` | いいえ | `3` | 1 回の要求が一時的に失敗したときの再試行の回数 |
| `TimeoutInSeconds` | いいえ | `120` | 1 回の要求のタイムアウト (秒) |

同じ名前の設定は、環境変数、ユーザーシークレット、`appsettings.json` の順に優先されます。

`appsettings.json` は省略できます。使う場合は、`repos/appsettings.sample.json` を `repos/appsettings.json` にコピーします。**パスワードは書かないでください。** 書いてあると、プログラムはエラーを表示して終了します。

パスワードによるサインインは、多要素認証を使う環境では失敗します。無人で動かす検証のとき以外は、`Password` を設定せずにブラウザーでサインインしてください。

### 3. 実行する

```powershell
cd repos/FileOperations/FileOperationsWithStream
dotnet run                              # 付属の 25 MB の PDF を送る
dotnet run -- "C:\work\report.pdf"      # 指定したファイルを送る
dotnet run -- --keep                    # 行とファイルを残し、アプリで確認する
```

プログラムは、行の作成、アップロード、ダウンロード、内容の比較を順に行い、最後に行を削除します。`--keep` を付けると、成功したときは行とファイルを残します。

### 4. アプリで確認する

`--keep` を付けて実行した後、モデル駆動型アプリ「MyFile 確認」を開きます。一覧には、新しい行から順に表示されます。行を開くと、ファイルのダウンロードと、画像の表示や追加ができます。

## 大きいファイルの扱い

- ファイルを 4 MB のブロックに分けて送り、ブロックを送るたびに進捗を表示します。
- 通信の切断、タイムアウト、サーバーの一時的なエラー (408、429、5xx) では、失敗したブロックだけを最大 3 回まで送ります。1 回の送信の中でも、`MaxRetries` の回数だけ再試行します。権限の不足などのエラーでは再試行しません。
- Ctrl+C で取り消せます。取り消したときと失敗したときは、作成した行を削除します。
- すべてのブロックを送ってから確定するため、途中で止まっても、列に不完全なファイルは残りません。
- 列のサイズの上限が足りず、ファイルが 100 MB 以下の場合は、上限を 100 MB に広げます。100 MB を超えるファイルを送る場合は、先に列の上限を変更してください。

ダウンロードは 1 回の要求で行い、内容をメモリに読み込みます。

## 変更履歴

- 1.1.0.0: 接続先をユーザーシークレットか環境変数から読むように変更。ブロックに分けたアップロード、再試行、進捗の表示、取り消しを追加。アプリ「MyFile 確認」を追加
- 1.0.0.0: 最初のバージョン

---

Copyright (c) 2023 YA-androidapp(https://github.com/YA-androidapp) All rights reserved.
