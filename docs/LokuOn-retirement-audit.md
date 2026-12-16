# LokuOn 廃止に向けた取り込み候補（2026-12-16 調査）

旧版: ghghuser/LokuOn（最新 2026-12-07）。調べた範囲: 旧版 PROJECT.md・docs 全部・設定項目・文言(ja.ini)・CI・テスト名・出力デバイス・エンジンの時刻補正。
**画面（WPFの操作）とコードの細部は全行までは未確認**（調査が上限で中断）。「無い」は grep と該当コード確認のうえ。

## A. LokuOnX に無い・取り込む価値あり
1. **ビット深度の選択（高）**: 旧版は flac/wav で 16/24 bit、wav は 32 bit float（`Preset.BitDepth`、MainWindow.Settings.cs:283-289、1時間の目安サイズにも反映）。LokuOnX は 16bit 固定（FormatSummary.cs:23）。
2. **設定のバックアップ ZIP（中）**: ⚙「設定をバックアップ(ZIP)」（保存のみ。settings.ini・Profiles 等。旧版 SettingsBackup.cs）。LokuOnX は ini の .bak と LangBackup のみ。
3. **英語UI（中）**: 旧版 en.ini 全キー＋⚙の言語切替＋全キー網羅テスト。LokuOnX は ja のみ（Lang 切替の枠は有り・M12-⑤）。キー体系は別。docs/PLAN-localization.txt。
4. **FFmpeg パスの手動指定（低〜中）**: 旧版 `FfmpegPath`（空欄＝ffmpegフォルダ自動、ファイル選択）。LokuOnX は同梱固定。
5. **時間表示スタイル（低）**: 旧版 `TimeStyle`（自動「1:05:30」／分のみ「125:30」）。
6. **録音中に閉じる確認のオン/オフ（低）**: 旧版 `ConfirmCloseWhileRecording`。LokuOnX は常に確認。
7. **自己テスト（中）**: 旧版 PcmTests（16/32bit変換のビット一致）・ReuseTests・BackupTests に対応するテストが LokuOnX に無い（1・2を入れるとき一緒に）。
8. **CI（低）**: 旧版 sonar.yml の除外 3 件（S1244/S2245 を tests/**、S6549 を FfmpegTools）と sonar-issues.yml（手動で Issues 一覧をログ出力）。LokuOnX は S1244 を全 .cs で除外のみ。Actions の SHA 固定は旧版は全部、LokuOnX は一部（バックログ済み）。
9. **Sonar 対応の手法（低）**: LibraryImport 化・GeneratedRegex・Fp.Eq（小数比較）。LokuOnX は未適用（Sonar が指摘してから）。

## B. 旧版にだけあるが取り込まない（既決・理由）
- 録音ジャーナルによる復旧名の復元（§3-1 で復旧名は固定と決定済み）／WSOLA 自作の速度変更（atempo 採用）／プロジェクト3分割／VST（旧版も保留。調査は旧版 docs/INVESTIGATION-vst.txt）／簡単モニター（旧版も未実装。出力カードで代替）。
- 旧版 MinTrackSeconds（無音分割の最短ファイル秒）: 旧版の設定欄だけでエンジン側の使用箇所が見当たらず（要確認）。LokuOnX は分割最短10秒の別仕様。

## C. LokuOnX に同等以上あり（確認済み）
出力のMixFormat・再試行5通り（OutputDevice.cs:88）／出力FX（リミッター・EQ・ローカット）／入力FX＋ゲート／ピークはエフェクト前（Dry）／背景効果（Mica・アクリル）／単一起動（SHA256）／ホットキー（開始・停止・一時停止・分割）／24時間強制分割／スリープ防止／クラッシュログ／LICENSE（非商用・再配布禁止）／ffmpeg ライセンス同梱／FFmpeg取得の再試行とエンコーダー検査／絞り込み・ごみ箱・名前変更／入力名・出力名／時計ずれ補正（TrimResampler）／出力の入力共有（InputHub＝旧 SourceReuse 相当）／プロファイル JSON（旧版は LokuOnX 形式を読める）。

## D. 旧版側で必要なら（廃止前の注意）
- 旧版の settings.ini は LokuOnX と形式が違い、読み込めない。旧版の Profiles\*.json／Presets\*.json は、LokuOnX の Profiles に **同形式では置けない**（旧版→LokuOnX 方向の変換は未実装）。旧版のプリセットを引き継ぎたいなら変換が要る（要望待ち）。
- 旧版リポジトリは公開。廃止＝アーカイブ化（READMEにLokuOnXへの案内）が安全。
