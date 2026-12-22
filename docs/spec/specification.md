---
type: spec
owner: ai
---
<!-- spec-doc:last-reviewed-commit=<初回実行時に /spec-doc が自動記入> (対象リポジトリ名) reviewed-at=YYYY-MM-DD -->

# 仕様書

<!--
このファイルは /spec-doc コマンドが git 差分から自動で追記・更新する。
- 先頭のマーカー行は /spec-doc が「前回どのコミットまで確認したか」を記録するためのもの。
  手で編集しない（初回はマーカーなしのままでもよく、その場合 /spec-doc が初回モードで動く）
- 構成: 対象（機能 / モジュール / API / 設定 など）ごとに節を分ける
- 実装手順ではなく「何が・どう振る舞うか」（仕様・挙動・設計意図）を書く
-->

## 4G LTE の予備試験

wavepi（Pi 4）の保存済み brcmfmac43455 ファームウェアは Nexmon CSI 7.45.189。起動ログの 7.45.265 とは区別する。Wi-Fi フレームの CSI から LTE 受信用の連続した生 I/Q は得られない。内蔵無線での生 I/Q 取得は未確認。

work/lte_pss.py は同じ関数で生成した参照波形と合成入力を使う自己試験。Windows と wavepi で PSS 3 種の位置検出と雑音のみの棄却を確認。実波形・送受信・基地局接続は未検証。

### wavepi の受信データ転送上限

wlan0 の sysfs リンク先は mmc1。/sys/kernel/debug/mmc1/ios の観測値は SD High Speed、4 bit、実クロック 41,666,667 Hz。観測時の片方向理論上限は約 20.83 MB/s（実効速度は未測定）。I/Q 各 16 bit なら 7.68 MS/s は 30.72 MB/s となり、このまま連続転送できない。1.92 MS/s は 7.68 MB/s だが、チップ側での帯域制限・間引き可否は未確認。

### 短時間の生 I/Q 取得要求

work/probe-iq.sh を wavepi で実行。標準 7.45.265 と Nexmon CSI 7.45.189 の両方で nexutil の GET_VAR（262、1024 bytes）を試した。ver は成功。sample_collect と sample_data は各 3 秒でタイムアウトし出力 0 bytes、直後の bcmerrorstr はいずれも error -23（BCME_UNSUPPORTED）。取得条件の構造体を指定しない機能照会であり、収録開始は確認できず。チップ自体の可否は未判定。標準版と wlan0 の管理状態を復元し eth0 接続を確認。4096 bytes では ver もタイムアウトするため対照試験が必要。

### BCM43455c0 の Sample Collect 診断

wavepi の ~/wavescope/csi/nx（fe7c748）と nexmon_csi（1232edf）の既存ビルドを利用。~/wavescope/iq.skMv93/ に version.mk と nexmon_csi ディレクトリ（patch に改名）をコピー。work/iq-status.inc を patch/src/ioctl.c の switch(cmd) { 直後に挿入。nx で source setup_env.sh 後、LD_LIBRARY_PATH の先頭に ~/wavescope/csi/libs を追加し patch で make brcmfmac43455-sdio.bin を実行。生成物を同作業ディレクトリの fw/brcm/brcmfmac43455-sdio.raspberrypi,4-model-b.bin に配置した。SHA-256 は b401a9e4d0773d76bd86fbb77b6d9b5ddacb235ed58def6c1f4270b8a0dd2dc9。

有線接続、wlan0 未接続、標準版 7.45.265 で実行。Pi 上で sudo bash probe-iq.sh --status /home/toaru/wavescope/iq.skMv93/fw を使う。信頼済みの診断版のみ指定する。無線ドライバを一時再ロードする。

IOCTL 611 は 16 バイト固定、先頭 49 51 01 00 は識別子と版。続く 16 bit 低位バイト順の制御、開始、停止、現在、上位、現在上位は 0、0、0xafff、0、0、0。2 回のロードで各 3 回一致。標準版へ復帰。波形ではなく、領域の占有状況や使用可能容量も未確定。

[Pair-Fi](https://github.com/seemoo-lab/pair-fi/blob/main/firmware/pairfi-nexmon-patch/src/pairfi.c) の BCM4389c1 用 phy_ac_tof_sc 等を BCM43455c0 に直接適用できない。対応する受信経路選択、バッファの排他制御、収録開始と停止・復元手順は未特定。診断版はこれらの書き込みを行わない。

### BCM43455c0 短時間収録の実機試験

上記診断版に続き、work/iq-status.inc と work/iq-burst.inc をこの順に同じ switch に挿入しビルド。Pi の ~/wavescope/iq.skMv93/burst/brcm 配下に配置。最終版 SHA-256 は 8e690df8c87a7741350899ed486fb990eacc298b94055957c41e321561abef0f。実験専用。初回の試作は packed 構造体への操作が 8 bit 命令に分割されて無線 FW が停止した。標準版へ復旧後、明示的な 16/32 bit アクセスに修正。

[公開ドライバ](https://github.com/RMerl/asuswrt-merlin.ng/blob/main/release/src-rt-5.04axhnd.675x/bcmdrivers/broadcom/net/wl/impl87/main/src/wl/linux/prebuilt/wl.o_saved-4908-arm) の phy_ac_sample_collect、phy_ac_sample_data と [Broadcom WL 資料 p.117](https://device.report/m/5c3ed7d305b4daedef930e21ef5dd21b227ca8d12244ac3402955f45f0fd7c4a.pdf#page=117) を参考にした。他機種のモード 5～8 から推定した候補は RX Farrow、IQ 補正、DC フィルタ、RX フィルタ。Pi で各段への対応は未確定。

有線で wlan0 未接続時に sudo bash probe-iq.sh --burst /home/toaru/wavescope/iq.skMv93/burst を実行。6ch、20 MHz。IOCTL 612～615 は MAC 停止中に 0xafa0～0xafff を退避し連番を書いて照合。PHY 0x467 に順に 0x11、0x15、0x19、0x1d を個別設定し D11 0xb2e に 5 を書いて単発収録。初期試験の 0x01 は全ゼロ。最終版では各回 96 ワード全ての連番が消失し停止位置 0xafff 到達、元のバッファと復元後の読み出しが一致。全 8 回は独立した窓。両試験後に標準 7.45.265 へ復帰。

python work/decode-burst.py outputs/iq-run3.txt outputs/iq-run4.txt で CSV 化。raw32 が原本に対応し、各 10 bit 符号付き列は仮解釈。run4 では各設定で 0x03ffa07c が 32 回出現。run3 の 0x1d は半分ゼロ。既知の受信信号に対する位相・周波数応答、実サンプル周期、I/Q 順序、挿入語の規則は未確認。LTE 入力として未検証。

### airDK のビーコンと受信波形の照合

実験版 reverse の SHA-256 は 7886b441c571fc8672ff1a45eebbc7a56fc3e45a29f3dc9267c2a31a496fa5bc。前節と同じ手順でビルド。Pi の有線接続、標準版、wlan0 未接続時のみ使用。信頼できるローカルスクリプトの絶対パスを指定する。コマンド例は sudo bash probe-iq.sh --burst /home/toaru/wavescope/iq.skMv93/reverse --beacons /path/to/beacon-iq.py --shift。標準出力を保存し python work/iq_spectrum.py outputs/iq-shift7.log、python work/iq_plot.py で再集計する。実機では Python 本体を標準入力で渡した。実験版は IOCTL 616 で PHY 0x11 の収録直前に TSF 下位32 bitを返し、順次読み出しとアドレスを毎回指定する逆順読み出しを照合する。

6ch、1 Mbps、102400 µs 周期の airDK の強い方を基準に次のビーコンを予測した。受信を一時停止するため個々の波形とビーコンの対応は確定しない。対照は予定時刻の 37 ms 後で、他の無線通信は排除していない。

収録完了待ちのループ値が 3/4 なら 3 列に分けて異なる値が最多の列を選ぶ（32 ワード）。11/12 ならそのまま 96 ワード。先頭と第3の 10 bit が一致する場合に下位2フィールドを符号付き 10 bit と解釈。上位 2 bit が 01020300 の巡回ならそのまま、全ゼロなら虚部反転。その他は除外。これは観測に基づく推定で、絶対位相や I/Q の物理配線は未確定。40 MS/s はチャンネル差からの推定。複素二乗の FFT ピークを半分にした周波数は 20 MHz 周期で折り返す。

最初の shift1/2 は 7→5ch で符号反転。shift5 は3列型で 240 中 16 窓がタグ不一致。shift6 は全幅型で符号反転とタグの関係を確認。独立の shift7（6,5,6,7,6,5ch、各20対）では除外ゼロ、予測±0.5 MHz 以内は補正前70、補正後108、対照26（各120）。中央値は5/6/7chで +4.961/-0.039/-5.039 MHz。shift5～7 の計720窓で逆順照合・目印消失・復元を確認。周期性はチップの収録バッファ内にすでに存在。3列型は同じ長さでも完了待ちが短く、再ロードで全幅型に変わり得る。発生を切り替える内部設定と余分な列の由来は未特定。連続取得や LTE の試験ではない。

### LTE 同期解析用の拡張収録

BCM43455c0 7.45.189 用。前節の診断版と同様に work/iq-status.inc と work/iq-window.inc のみを switch(cmd) の直後に挿入した。iq-burst.inc は併用しない。実機は ~/wavescope/iq.skMv93/window/brcm 配下、SHA-256 は fbbc377bea35ab9b703de3c6c8d6e664895119a8ce205b7351a2f3e495bcd863。パッチ領域 16384 バイト中 15794 バイトを使用。標準版への復旧確認済み。実験版を常用しない。

有線接続で wlan0 未接続の wavepi に限る。信頼済みの試験ファイルで sudo bash probe-iq.sh --burst /home/toaru/wavescope/iq.skMv93/window --beacons /path/to/window-iq.py を実行し、出力を新規ログに保存する。実験では同じ Python 本体を標準入力で渡した。--beacons は既存の受信スクリプト実行分岐の名称で、本試験はビーコンに同期しない。

- IOCTL 630～634 で 768、3072、6144、9024、11520 ワードの単発収録。末尾固定、先頭は 0xb000 から長さを引いた位置。MAC 停止中に退避、連番確認、収録、復元、照合を実行する。初期版は二重確保で 6144 ワード時に不足。最終版はパッチ内 2880 ワードとヒープを組み合わせ、192 ワードずつ復元した場所を収録結果に再利用する。試験した最大値がチップの上限とは限らない。
- IOCTL 637 は同じ収録の 192 ワードを順次返す。次の収録で未読データを破棄。638 は解放。複数クライアント同時利用不可。Python 側で通番、ページ位置、復元結果を確認する。
- python work/inspect-window.py outputs/iq-window5.log outputs/iq-window6.log outputs/iq-window7.log で各 CSV を再生成。タグの周期と重複フィールドが一致する窓だけをリトルエンディアン complex64 として保存する。周期確認では周期の整数倍の欠落までは排除できない。TSF 差は開始・停止のレジスタ操作を含み、時刻の分解能は 1 µs。
- 11,520 ワードの各4回で、window6 は TSF 288～289 µs、window7 は 144～145 µs。各々 11,520、5,760 サンプル相当で全窓のタグ・重複フィールド一致。window5 は 97 µs で3列型、タグ不一致のため解析対象外。最大サイズ同士の空白は全3ログで 124,750～184,480 µs。現在の nexutil 起動と60ページの分割読出しを含む。SDIO の観測時理論上限 20.83 MB/s に対し 40 MS/s × 4 byte は 160 MB/s。生波形の無欠落転送にはチップ側での帯域制限と間引き等が必要。
- [3GPP TS 36.211](https://www.etsi.org/deliver/etsi_ts/136200_136299/136211/18.00.01_60/ts_136211v180001p.pdf) 6.11、6.12 に基づき 15 kHz、通常 CP の FDD を仮定。PSS 有効部は 66.67 µs、隣接 SSS と PSS は CP 込みで 142.71 µs。窓内に信号が収まるタイミングが必要。5 ms ごとの出現を単発で保証できない。
- python work/verify-pss.py outputs/iq-window6.5.cf32 などでオフライン試験。window6、7 の通番 5～8 を使用。Wi-Fi 6ch 実測を DC 除去・正規化し、合成 PSS 3 種を各々実効振幅約2倍で先頭・中間・末尾に加えた。24/24 で種別と開始位置が一致。背景だけの最大正規化相関二乗は 0.0022～0.0058、重畳後は 0.793～0.807。周波数ずれ、弱信号、SSS 復号、実 LTE 電波は未検証。

### LTE Band 46 の受信試験

[CYW43455 データシート](https://www.infineon.com/assets/row/public/documents/non-assigned/49/infineon-cyw43455-datasheet-en.pdf) の WLAN 受信特性は 2400～2500 MHz と 4900～5845 MHz。wavepi の標準 iw phy では 2.4 GHz の有効中心周波数は 2412～2472 MHz、14ch 無効。[国内 BWA](https://public-comment.e-gov.go.jp/pcm/download?seqNo=0000325542) の 2545～2645 MHz は公称範囲外。今回この帯域や通常の携帯電話下りへの PLL 変更は行っていない。

[TS 36.104 §5.7.3 表の注3](https://www.etsi.org/deliver/etsi_ts/136100_136199/136104/13.14.00_60/ts_136104v131400p.pdf) の 20 MHz Band 46 と重なる 36～64ch、100～140ch（4ch刻み）の19中心周波数で、既存の window 版を一時使用。5GHz で開始しモニター受信のみ。選局値を読み戻し、44ch で airDK のビーコンも確認。各周波数の絶対精度は未校正。LTE LAA 発信局の存在は不明。

試験は前節と同じ条件で sudo bash probe-iq.sh --burst /home/toaru/wavescope/iq.skMv93/window --band46 /path/to/window-iq.py --band46-wide。再測定は末尾を --band46-repeat に変更。実際は Python を標準入力から実行。集計は python work/band46.py outputs/band46-e.log outputs/band46-f.log outputs/band46-h.log。前段の a～d と再試験 g は3列状態で解析対象なし。標準 7.45.265 と有線接続に復帰。

[TS 36.211 §6.11](https://www.etsi.org/deliver/etsi_ts/136200_136299/136211/18.00.01_60/ts_136211v180001p.pdf) に基づく PSS 3種類について、40 MS/s 仮定で帯域制限後 2 MS/s に間引き、両方の虚部符号、±250 kHz（5 kHz 刻み）で短時間相関を探索。暫定しきい値は正規化相関二乗 0.45。検出感度・誤警報率は未校正。実測背景への強い合成信号重畳は3ログ各3種類成功。単独の相関ピークだけでは LTE 確認にはならない。

outputs/band46-summary.csv は e、f、h の .pss.csv を周波数別に集計。全19周波数でタグ一致234窓、合計50.976 ms、最大0.1522。タグなしの参考108窓を含めると342窓、合計82.08 ms、最大0.1650。しきい値超過なし。各窓は144または288 µsで分割取得。LAA の discovery signal を捕捉できた保証はなく、局の不存在を示さない。

### 4G・5G用のI/Qメモリ試験と実電波の受信

[公開のNexmon SDR](https://github.com/seemoo-lab/mobisys2018_nexmon_software_defined_radio) は Pi 3B+ の BCM43455c0 7.45.154 向け。[送信処理](https://github.com/seemoo-lab/mobisys2018_nexmon_software_defined_radio/blob/master/src/ioctl.c) は同チップの単発再生ビットが未特定。Pi 4 7.45.189 への送信移植は未検証。今回の試験には再生開始、送信設定、PLL 書き換えを含めていない。先行の PLL 試作は 6ch から 5ch の対照試験で状態値が元の 1 に戻らず 4、標準版の再ロードで復旧。Band 41 の試験には至らず。RX_PLL_TEST と IQ_RAM_TEST は一緒に使わない。

Pi の ~/wavescope/iq.skMv93/ramtest/brcm に試験版を保存。SHA-256 は 1dabc3470e01b31b05d39e3a4e9f9280a09cc27c594098efe44f7e1df73e78b9。既存の window 版と同じビルド手順で IQ_RAM_TEST のみ定義し iq-ram.inc を src に置く（実際のビルドでは include 行をファイル内容で展開）。IOCTL 650 で固定長 192 ワード×14 ページを用意し、651 で MAC 停止中に 2688 ワードの退避、書き込み、読み戻し、復元と照合を行う。637 で読み戻し値を回収。再生制御は読み取りだけ。実験は probe-iq.sh --burst の --beacons 分岐に iq-ram-test.py と window-iq.py をこの順に連結した標準入力を渡した。

outputs/iq-ramtest1.log ～ iq-ramtest3.log の3回で LTE PSS と NR PSS 各3種（15 kHz、40 MS/s 換算、有効部2667点とゼロ埋め21点、上位16 bit I、下位16 bit Q）を照合。各回 64512 バイトが一致し復元エラーなし。NR は [TS 38.211 §7.4.2.2](https://www.etsi.org/deliver/etsi_ts/138200_138299/138211/16.08.00_60/ts_138211v160800p.pdf) の系列を使用。2.4 GHz 6ch 受信は初回が3列でタグ乱れ、2回目がタグなし。3回目は全8窓でタグ一致。最大4窓は各11520点、TSF差288～289 µs。標準版7.45.265と有線接続に復帰。

python work/inspect-window.py outputs/iq-ramtest3.log で抽出後、PowerShell で python work/check-ram.py outputs/iq-ramtest3.log (Get-ChildItem outputs/iq-ramtest3.*.cf32).FullName を実行。チップで照合した参照波形とローカル生成値の SHA-256 一致を確認し、7窓のコピーに強い合成波形を加えて42件全てで種別と位置（許容10点）を検出。発振器、DAC、空中線による送信、内部RFループバック、実基地局との同期や接続の証拠にはならない。

### BCM43455c0 の内部 RF ループバック調査

wavepi 上の 7.45.189 と標準 7.45.265 の両ファイルで wlc_phy_papd_cal_acphy、wlc_phy_gen_load_samples_acphy_papd、送信 I/Q・LO 校正の失敗メッセージ、phy_rxiqest を確認。校正関連の処理があることを示唆するが、任意波形を送信 DAC から RF 経由で受信 ADC に戻せる証拠ではない。PAPD 校正前に MAC 停止を要求するメッセージもある。MAC 停止はアンテナ出力の遮断を保証しない。

比較用 wl.o には phy_ac_papd_radio_lpbk_setup_tiny、phy_ac_tssi_loopback_path_setup と DMA 用ループバックがあるが、20691 名のシンボルは見つからなかった。Nexmon patches/common/wrapper.c の wlc_phy_tssi_radio_setup_acphy と wlc_phy_poll_samps_WAR_acphy は BCM4339 向け。Pi 4 用 NVRAM の swctrlmap_2g と swctrlmap_5g は異なり、校正時のスイッチ状態や RF 漏洩量は未確認。[CYW43455 のテストモード](https://www.manualslib.com/manual/3046990/Cypress-Cyw43455.html?page=21) にある通常・遅延ループバックは Bluetooth 用。

無放射を条件にする場合、校正モードを起動する根拠は不足。送信側のどこからどこへ帰還するか、PA・アンテナの遮断と復帰が成り立つか、I/Q を同時取得できるかを独立に確認する必要がある。今回は既存ファイルと設定の読み取りのみで、校正・送信の起動や無線設定変更は行っていない。

### BCM43455c0 の PAPD 校正とアンテナ経路の静的解析

wavepi に保存した未改変 7.45.189（ロード基準 0x198000）で `python3 work/papd-audit.py brcmfmac43455-sdio.bin` 相当の検査を実施。SHA256 一致、Thumb の文字列参照 4 件と直接呼び出し 11 件を確認した。以下の関数の役割は文字列と逆アセンブルからの推定で、標準版 7.45.265 へのアドレスの流用は不可。

- 0x1da4b0 付近の校正処理は 0x1da4d2 で MAC 停止に関する診断文字列を参照。0x1d4da4、0x1d116c、校正本体候補 0x1d9430、0x1d06fe、0x1d77f8 の順に呼び出す。波形生成候補 0x1d2ddc への呼び出しは 0x1d834a にある。
- 0x1d116c は帯域別に分岐。無線レジスタ操作候補の引数は 2.4 GHz 側で 0xc4、0xba、0xc3、0xbb、0x60、0xc2、5 GHz 側で 0xb0、0xb9、0xaf、0x78、0xae、0x6d、0xb7。校正後の 0x1d06fe にも共通の番号があり、帰還設定と解除の調査候補。元の値への完全復元、PA 出力の分岐点、受信 ADC への接続は未確定。
- FEM 制御テーブル設定候補は 0x1d7332 → 0x1d3a3c → 0x1d378c。校正入口からの直接呼び出しは確認できず、間接呼び出しや ROM、マイクロコードの関与は未判定。Pi 4 の設定ファイルは femctrl=0 で、これをアンテナ遮断の意味には解釈できない。

次に必要なのは 20691 の帰還・PA 制御ビットの対応、基板の RF スイッチ真理値表、設定遷移中を含むアンテナ側のアイソレーションの裏付け。内部帰還の成立と外部漏洩は別々に検証する。今回は保存ファイルのみを調べ、校正や送信は起動していない。

### Radio 20691 の PAPD ビット抽出（7.45.189 限定）

wavepi 上で work/papd-audit.py に保存済み bin、work/papd-fields.py に同じ版の Thumb 逆アセンブル fw.lst を渡して検証。後者は選択した基本ブロックだけを解釈し、各行を帯域、Radio 番号、設定時 mask/value、解除時 mask/value の順で十六進表示する。ハイフンは抽出範囲にマスク操作なし。アドレスと版の一致は前者で別途確認する。実レジスタの観測値ではない。

0x1e2d62 は 0x1df55e で読み、(旧値 & ~mask) | (値 & mask) を 0x1df574 で書く。間接ポートは +0x3d8 / +0x3da。呼び出し元 0x1da65c の引数は両方 3。2.4 GHz で 11 個、5 GHz で 12 個の設定先を抽出した。

- 0x60 / 0x78 の bit 0 は帯域別に設定後クリア。bits 2:1 と 0xc2 / 0xb7 の bits 6:5 は引数連動。帰還の有効化や減衰量との対応は仮説。
- 共通の 0x81 bit 1 は設定後クリア。0xe7 bit 11 はセット、0xdf bits 9:6 はゼロ。後二者は構造体 +46、+38（十進）にそれぞれ退避し、解除時に全幅で書き戻す。0x7f bit 0 は設定時クリアのみを確認。いずれもアンテナ遮断の証拠はない。
- 0x1d1366 が渡す 0x1fe004 の 126 半ワードは全 42 件が PHY 側のマスク操作。表内の累積 mask/value は 0721=036d/036d、0729=036b/030a、0724=03ff/03ff、0736=03ff/0151。0736 の一部は途中でクリア後にセットされる。表外の処理や過渡状態を含む出力の保証には使えない。

次に照合すべき対象は PHY 側の制御信号と基板 RF スイッチの対応、他の校正でも共通に使うビット、遮断中の漏洩量。送信・校正・無線設定変更なし。

### PHY 4 レジスタのビット比較（BCM43455c0 7.45.189）

wavepi で `python3 work/phy-tables.py brcmfmac43455-sdio.bin fw.lst` 相当を実行。SHA256 照合後、0x1e2dfc の呼び出し直前 8 命令行以内の即値とリテラルから設定表候補を抽出。分岐 0x1cf5d6 の非ゼロ側は個別検査した。間接参照や ROM を網羅しない。以下は書き込み指示で、読み戻しや端子の測定値ではない。

| PHY | PAPD 表 0x1fe004 での操作 |
|---|---|
| 0721 | bits 0,2,3,5,6,8,9 をセット |
| 0729 | bits 0,5,6 をクリア、1,3,8,9 をセット |
| 0724 | bits 0〜9 をセット、0,4,6,8 は再度セット |
| 0736 | bits 0,4,6 は 0→1、8 は 1→1、1,2,3,5,7,9 は 0 |

0x1cf5e2 の非ゼロ側（表 0x1fdc72）では 0721 bit 8 をセットし 0729 bit 8 をクリア。ゼロ側（0x1fd7e0）ではこの対に触れない。続く共通表 0x1fd7ec は 0721 bits 6,7 をセットし 0729 bits 6,7 をクリア。別経路 0x1deec6 の表では 0729 全幅ゼロ、0721 全幅 1。制御の上書き許可と指定値の対という解釈に整合するが、PAPD 表の末尾は 0721 bit 2 と 0729 bit 1 で異なる。bit 8 は比較対象間で値が逆になるが PA との対応は未確定。

0x1d7d14、0x1d7d84、0x1d7d3e、0x1d7e02 付近は順に構造体オフセット 120、122、148、150 の値を全幅で書き込む。表だけでは初期状態や終了後の状態を保証できない。通常送受信や I/Q 校正との対応、PA・アンテナスイッチの信号名と極性、外部漏洩は未確認。実機での処理は保存ファイルの解析のみ。

### PA 停止時の帰還とベースバンド折り返しの検討

wavepi の 7.45.189 保存ファイルで work/phy-tables.py を再実行。Radio テーブル 4 個の全 28 操作で命令種別 4（Radio マスク変更）を確認。wlan0 は開始・終了時とも down。校正や波形再生は実行していない。

- 0x1d4774 と 0x1d4886 は 0x1cf4ec を引数 1 / 0 で呼び、直後にどちらも 0x1d1064 で Radio を設定する。0x0729 bit 8 をクリアする側も Radio を操作するため、bit 8 だけで PA 停止や非放射は判定できない。
- 分岐表 0x1fd966 / 0x1fd98a はそれぞれ 0x7d・0x7e / 0x7b・0x7c を操作。後者の退避・復元は 0x1d1064 と 0x1d0658 内に見当たらない。共通表 0x1fd9ae / 0x1fd9de では PAPD と同じ 0x81 bit 1 と 0xe7 bit 11 をセットするが、0xdf bits 9:6 は PAPD と逆で全て 1。これらは経路の差を調べる手掛かりで、PA の状態を示す根拠はない。
- TXIQLO 失敗診断直前の 0x1db4b0 には 0x1d15e8 で Radio を変更する処理と、0x1d83ae → 0x1d2ea0 で波形生成候補を呼ぶ処理がある。Radio 設定は RF 放射の証拠にもならない。DAC 前から RX デジタル入力、またはミキサー手前から ADC に戻す選択信号は未同定。
- 比較用 wl.o の wlc_phy_radio20708_loopback_adc_dac は別 Radio 用。D11 DMA 折り返しは PHY I/Q 経路を検証しない。Nexmon の wlc_phy_tx_tone_acphy の dac_test_mode も対象版の対応は確認できない。

### BCM43455c0 の DAC テスト分岐（7.45.189）

wavepi の保存 bin に work/dac-audit.py を実行し SHA256、命令列、診断文字列、分岐表 6 項目を照合。wlan0 は down。波形再生・校正は実行していない。

0x1d83ae の第5引数（他機種の dac_test_mode 相当と推定）は r6 経由で 0x1d81c0 の第6引数 r9 へ渡る。波形生成候補 0x1d2ea0 は冒頭で r3 を上書きする。r9 == 1 の場合、PHY 0x471 bit 0 と帯域依存のマスクを OR する。chanspec & 0x3800 が 0x2000、0x1800、その他の順に OR 値は 6、4、2。既存値に依存し確定値ではない。他方は bit 0 をクリアする。

テスト側は 0x1d8220 で 0x1d6a3c を引数 0 で呼び、通常再生の 0x460〜0x463 操作を飛ばす。0x1d6b08 のポインタは wlc_phy_force_rfseq_acphy を指す。引数 0 は PHY 0x402 bit 0 をトリガーし 0x403 の対応ビットを監視する。実際の遷移先と PA 状態は未特定。RF 制御を伴うため無放射の根拠にできない。

既存の PHY 0x467 は収録位置の選択候補で物理 ADC 入力の切替とは未確認。テスト分岐で DAC 出力先と ADC 入力を接続する操作は特定できなかった。対象版以外や ROM 内の別経路の有無は未判定。

### RFSEQ 遷移と ADC 観測経路（7.45.189）

DAC テスト側の引数 0 は 0x402 bit 0 を要求する。0x1d6b36、0x1d6b3e は引数 0→1 を連続指定。6 種のマスクは [Linux b43 N-PHY](https://codebrowser.dev/linux/linux/drivers/net/wireless/broadcom/b43/phy_n.h.html#283) の RX2TX、TX2RX、RST2RX、ゲイン更新 H/L/U と整合する。別 PHY からの推定で、送信側への遷移が有力。PA 通電や放射の実測ではない。wavepi で work/rfseq-compare.py に対象 bin と比較用 wl.o を渡し、名前付き RX2TX/TX2RX 命令列 20 件を比較。先頭 16 バイト以上の一致はゼロ。実行時のテーブル内容は未取得。

比較用 wlc_phy_init_adc_read と 0x1d4610 の PHY 参照順が 0x19e → 0x40f → 0x394 → 0x393 で一致。0x1d0b14 の条件付き経路では 0x1ceb4e が 0x393 bit 15 をセットし 0x394 に 0x0110 を指定。0x013 下位 12 bit を符号付きで積算・平均する。0x1d0b78 は Radio 0x7e、0x7d を扱う 0x1cfc98 とこの測定を組み合わせる。単一の測定値を得る観測経路であり、物理 ADC の入力選択や複素 I/Q の DAC 帰還は未確認。wlan0 は down のまま、保存済みファイルのみ解析。

### RFSEQ 実機 GET 照会（標準 7.45.265）

wavepi の eth0 経由、wlan0 down。work/rfseq-get.py を標準入力で実行。nexutil GET_VAR 262 の ver は 128 bytes で版一致。phytable は引数なし、候補 ID 7・offset 0・幅 16 指定とも 3 秒タイムアウト、0 bytes、直後の bcmerrorstr は error -23。別途 dump phytbl も同じ結果。brcmfmac の debugfs ディレクトリなし。テーブル値は取得できず、ゼロ値とは扱わない。ID 7 と対象版の対応も未確定。SET、ドライバ再ロード、ファームウェア切り替え、RFSEQ 起動なし。7.45.189 の静的解析と標準版の実機結果を区別する。

### RFSEQ 読み出し試験と復旧待ち

wavepi で一時版 7.45.189（rfseq.IcupJj、SHA256 fc1f21d13351f38f5b7740546f19dde0faf773da084e8a28b668319921db4313）の GET 631 を実行。テーブル候補 7 の先頭 256 語を 16 語ずつ読む初版。0x1d4210 経由の 16 bit 読み取り中、0x1df5b6（LR 0x1e341d、PHY 0x0f のデータポート）で trap。どのオフセットかは不明。正常応答なし。RX2TX、DAC 再生の要求なし。

自動復旧中に初版の EXIT 処理がドライバ取り外しを試み、brcmf_cfg80211_attach 内でカーネルエラー。wlan0 消失、eth0 継続。firmware_class の path は空、一時 NM 設定は削除済み。標準ファイルは上書きしていない。初版は再実行しない。

work/rfseq-read.inc は先頭 16 語に限定して再ビルド（rfseq.WZYaxq、SHA256 f48bdb288a73656bd1998519341dd4017f79550e973a65eb5de2d7bcc6ce1602）。work/rfseq-run.sh は復旧待機と版確認を追加。修正版の実機投入は未実施。停止原因は未確定。

### 再起動後の RFSEQ 取得成功

wavepi 再起動後、標準 7.45.265 の wlan0 と eth0 復旧を確認。rfseq.WZYaxq の修正版で省電力を一時解除し、GET 631 を 3 回実施。outputs/rfseq-run2.txt を python work/rfseq-decode.py outputs/rfseq-run2.txt で検証。全 3 回ともヘッダとテーブル 7 先頭 16 語が一致。初版失敗ログは検証で棄却。読み出し長と省電力条件が異なるため前回の障害原因は未確定。

`0042 0001 0005 0008 0002 0006 0003 000f 0004 0035 000f 0084 0036 001f 001f 001f`

work/rfseq-compare.py に未改変 7.45.189 bin、比較用 wl.o、run2 ログを渡し、0x202650 と全 32 バイト一致。0x1d7424 の参照先 0x1d76b0 がこの配列を指し、0x1d7432 で表 7 オフセット 0 に設定する。直後の表 7 オフセット 0x70 は 0x2022e2 の遅延候補（静的情報のみ）。比較用の複数の RX2TX 名付き配列と共通部分がある。実行時に DAC テストが同じ表を使うか、各命令が DAC、ミキサー、PA のどれを操作するかは未確定。

RX2TX 強制・再生なし。測定後の TX パケットカウンタ 0 は無放射の証明ではない。試験後に標準版 7.45.265、wlan0 unmanaged/down、eth0 接続、一時 NM 設定削除、今回の起動ログに trap / Oops なしを確認。

### RFSEQ 3 遷移の実機比較

wavepi 一時版 rfseq.zE0q3Z（SHA256 f3c140c54f3209ddaaeaca99e6c1e6df19c45ad62025fe6e8c39e3e3da59f7ad）で work/rfseq-six.inc の GET 631〜636 を使用。表 7 の 0x00/10/20 と 0x70/80/90 を各 16 語読み取り。3 試験とも途中で応答を取得できず終了した。正常ヘッダの 24 件を合算し、各領域 5/5/4、3/3/4 件で領域ごとの内容は完全一致。単一の同時スナップショットではない。以下で再集計する。

`python work/rfseq-six.py outputs/rfseq-six.txt outputs/rfseq-six2.txt outputs/rfseq-six3.txt > outputs/rfseq-six.csv`

比較用静的配列は順に 0x202650/0x2022a6/0x202368、0x2022e2/0x202388/0x202348。TX2RX 遅延の索引 14 は静的値 1 に対して実測 32。0x1d744e の +28 バイトへの 32 書き込みと一致。他の 95 語は静的値と一致。遅延単位は未確定。

[Radio 2069 用 b43 RFC](https://www.mail-archive.com/b43-dev%40lists.infradead.org/msg05074.html) を比較に使用。0x03 内蔵 PA、0x04 外部 PA 制御候補が RX2TX では索引 6→8、TX2RX と RESET2RX では 0→1 の順で 0x04→0x03 に反転。0x02 は送受信スイッチ、0x05 は送受信系電源制御候補。20691 固有の信号極性、実配線、DAC とミキサー個別制御は未確定。0x84/85 の上位ビットの意味も未確認。RFSEQ 強制、表の編集、再生は実施していない。各回標準版復元、最後に wlan0 down、eth0 接続、起動ログに trap / Oops なしを確認。

### RFSEQ と AFE の制御信号候補

wavepi の保存 bin（7.45.189）と fw.lst に work/afe-audit.py を実行。解析対象命令のバイト列と SHA256 を照合した。表 7 初期化の後に 0x1d75be〜0x1d765c で表 20 に書く 48 bit の初期値を、バッファの 16 bit 格納順で復元。実機の稼働中の値ではない。

| 項目 | 先頭語 | 第2語 | 第3語 |
|---|---|---|---|
| 0 | 0000 | 0002 | 0000 |
| 1 | 0034 | 0003 | 0000 |
| 2 | 0000 | 0002 | 0000 |
| 3 | 000c | 0003 | 0000 |
| 4 | 4000 | 0000 | 0000 |
| 5 | 0000 | 0000 | 0000 |

4 と 5 の差は先頭語 bit 14。前回の実測 RX2TX 索引 11 の 0x84、TX2RX 索引 4,7,8 の 0x85,0x84,0x85 が表 20 を参照するという仮説は未検証。RESET2RX には両命令がない。命令番号と項目番号の類似や初期化順だけでは接続先は決められない。比較用 wl.o の afeclkswitch と noafeclkswitch の命令列は双方に 0x3d と 0x3e が存在し位置が異なる。今回の実測 3 列にはどちらもない。

0x1d275a は Unsupported dac_rate の参照。200/400/600 の分岐を持つ処理で Radio 0xab の bits 3:1 と PHY 0x175 の bits 4〜6 を条件に応じて操作。DAC レート関連の候補であり、DAC の独立通電やミキサーの遮断の証拠はない。表 20 の読み出し関数は 0x1e3354 で PHY 0x16b を保存し bit 13 を立て、0x1e3454 で復元する。用途未確認のため実機では呼び出さず、wlan0 down、保存ファイルの解析のみ。DAC→ADC の物理接続も未確認。

### 表 20 のビット別比較と温度センサー経路

work/afe-audit.py を wavepi の 7.45.189 保存 bin と fw.lst に対して実行。outputs/afe-audit.txt に結果を保存。先頭語 LSB を bit 0 とした格納順で、6 初期値のうち 1 になる項目は bit 2,16 が {1,3}、bit 3 が {3}、bit 4,5 が {1}、bit 14 が {4}、bit 17 が {0,1,2,3}。残り 41 ビットは全行ゼロ。未使用とは断定しない。変化する 7 ビットに 5 種類のパターンしかなく、同時に変化するビットをこの初期値だけから個別に機能同定できない。物理的な 48 本の出力線との一対一対応も不明。

0x1cfc98 の引数検査で 0x1cfcde は swap の診断、0x1cfd0e と 0x1cfd1a は ACPHY_TEMPSENSE_VBE/VBG の診断を参照。Radio 0x7e bits 1,2 を立て、0x7d bit 1 で温度測定用の種別、bit 2 で swap を指定する。種別番号と VBE/VBG のどちらが対応するかは未確定。0x1d4748 系から呼ぶ 0x1d0b78 の四条件測定は (種別,swap)=(1,0),(0,0),(1,1),(0,1)。各 200 点を平均して 0x1d47be 以降で (A+C−B−D)/2 を計算する。この枝を複素 I/Q 帰還候補から除外。PHY 0x393/394 は観測側であり DAC 入力選択は示せない。表 20 と 0x84/85 の対応、ミキサー停止、他の内部帰還路の有無は未確認。今回は保存データの解析だけで wlan0 は down。

### RXIQCAL / TXIQLO の信号経路（BCM43455c0 7.45.189）

wavepi の保存済み bin に work/iqcal-audit.py を実行。SHA256 照合後、20 の Thumb BL 呼び出し先と TX 側 3 表の Radio マスク操作 23 件を復元（outputs/iqcal-audit.txt）。呼び出し箇所は静的情報で、分岐を含む。wlan0 は down。校正、RFSEQ 起動、波形再生は実行していない。

- RXIQCAL 候補 0x1d8bd4 は 0x1d4a64 で帯域別の Radio 設定を行い、0x1d83ae でトーンを生成・再生する。0x1d87d8 は PHY 0x270〜272 を使い、0x6c0〜6c5 から 3 組の 32 bit 値を返す。I/Q 統計量と整合し、連続波形の取得口ではない。0x1d8cd0 の測定後、状態 +0x804 が 1 の場合に 0x1d0df0 で経路を解除し再測定、0x1d4a64 で再設定する。入口で同フラグを 0 にするため、この枝が実際に通るかは不明。
- RX 設定・解除で Radio 0xe7 bit 11、2.4 GHz 側 0x60 bit 0 と 0xc2 bit 7 が反転し、0xc3 は退避・書き戻しがある。PAPD と共有するため帰還制御の候補だが、物理注入点の確定には至らない。
- TXIQLO 失敗診断直前の 0x1db4b0 は 0x1d15e8 の Radio 設定を経てトーンを要求。共通表 0x1fdf7a は Radio 0x7f〜0x83 などを設定。表 0x1fdfe0 の 0xdf bits 9:6 は 3 で RX 設定時の 0 と異なる。0x1db86a で PHY 0x380 に書き込み、上位 2 bit をポーリング。RX の生波形を返す証拠なし。
- 0x1d8ca4 と 0x1db776 はともに第 5 引数 0。通常再生側での PHY 0x460 bit 0 の起動を伴う。DAC テスト側を避けても RF 停止の証明にはならない。ミキサー手前での折り返し、PA とアンテナの遮断、受信 ADC への接続は未確認。

### Radio 20691 のミキサーと校正帰還位置

[CYW43455 データシート 図27](https://www.infineon.com/assets/row/public/documents/non-assigned/49/infineon-cyw43455-datasheet-en.pdf#page=52) の通常送信はベースバンドから帯域別 RF への周波数変換、通常受信は直接変換。校正の具体的な分岐点・注入点を確定する資料は見つからない。

7.45.189 の RXIQCAL 候補 0x1d4a64 は共通部の後、2.4 GHz 側では Radio 0x60/c2/bb/c3、5 GHz 側では 0x79/b9/af など異なる群を操作する。5 GHz 側 0x1d4b26 は引数 127 で 0x1d49d6 を呼ぶ。2.4 GHz 側はこの直接呼び出しを通らないが、別途 0x1d8a9a に条件付き呼び出しがある。

0x1d499a は表 32 の 48 bit を上位 40 bit から 16/16/8 bit、下位 8 bit に分解。0x1d49d6 は表 7 の 0x100/103/106 と 0x1d33d8 を使用する。比較用 wl.o の wlc_phy_get_txgain_settings_by_index_acphy と wlc_phy_set_txpwr_by_index_acphy に合致し、送信ゲイン設定と考えられる。work/iqcal-audit.py を wavepi で実行し、追加 8 呼び出しと転記した抽出式の 48 単一ビット入力一致を確認。表 20 とは異なる。127 はインデックスで送信停止を示さない。

帯域依存と送信ゲイン設定は RF 段を含む帰還と整合するが、ミキサーの稼働や分岐位置を証明しない。送信ミキサー前と受信ミキサー後をつなぐ経路、両ミキサーの停止状態、PA 遮断はいずれも未確認。保存ファイルのみ解析、wlan0 down、実回路の起動なし。

### ベースバンド LPF 校正の測定結果と用途

wavepi 上の保存済み 7.45.189 に対し python3 work/lpf-audit.py brcmfmac43455-sdio.bin fw.lst 相当を実行。outputs/lpf-audit.txt に結果を保存した。SHA256 と対象区間の命令バイトを照合。wlan0 は down、実回路の校正や再生は行っていない。

- 0x1d1cdc 付近の wlc_phy_radio20691_rcal は 4 bit RCal 診断を持つ別処理。0x1d1dfc は 3 段階の RC 校正候補。Radio 0x91 bit 0 を最大 100 回確認し、0x93 と 0x92 の下位 13 bit の差を取る。第 0 段は差に 101541 を掛け、構造体 +0x180 の値を 12 bit 右シフトした数で符号なし除算し、結果の下位 16 bit を PHY 内部状態 +0x152 と +0x154 に保存する。比較用 wl.o の wlc_phy_radio_tiny_rccal でも同じマスク、倍率、シフト、除算、2 か所への保存を確認。第 1 段の倍率は対象版 102051 と比較用 85000 で異なる。第 2 段は 0x94 bits 9:5 を使用。
- 0x1d03a0 は診断文字列から wlc_phy_radio20691_lpf_tx_set と同定。上記 2 値と 15 種類の bq_gain キー等に対応する係数を使い、乗算と 15 bit 右シフト、上限処理を経て Radio 0x47〜0x4c に設定する。0x1d733a 以降にも同じ内部状態の参照がある。
- RC 校正側の外部直接呼び出し先は Radio 変更・書き込み・読み取りと待機の 4 種。信号源の物理構成や RC 測定対象が実フィルターか複製回路かは不明。これらの区間には既知の波形生成、I/Q 収録、DAC→ADC 経路を選ぶ直接的な根拠がなく、任意の I/Q 波形を無放射で折り返せるとは判断できない。
