# WaveScope

Windows で Wi-Fi・BLE の信号や Raspberry Pi で取得した CSI を表示・記録する実験用ツール群。

- 夜間記録には Windows 側の [Night.cs](work/Night.cs) と Pi 側の [night.py](work/night.py)、[csi.py](work/csi.py) を使う。
- Pi の既存環境に更新する場合は、先に work/ap.txt を /opt/wavescope-csi/ap.txt に配置する。中身は対象 AP の BSSID 1 行。SSID airDK、44 ch、SSH 接続先 toaru@wavepi.local が前提。専用ファームウェアと params は別途必要。
- Windows 単体版は App.cs と BLE4.cs。PiApp、WaveCSI2、Trace、Five は各実験版のソース。
- 収録後の解析はリポジトリ直下から python work/an.py、python work/report.py、python work/extra.py の順に実行する。NumPy が必要。入力名と時刻は今回の収録専用で、再実行するとレポートを上書きする。

## ローカル保管分

outputs/ に配布時の EXE・ソース ZIP・画面例・収録原本・解析結果を保存。night.html と night2.html はブラウザーで開ける。旧 ZIP は実機設定を含むため共有前に確認する。outputs/、work/ap.txt、解析中間データは Git 管理外。
