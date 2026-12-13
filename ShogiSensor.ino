// ShogiSensor.ino — ホールセンサ9x9盤の状態をUnityへシリアル送信するサンプル
//
// 送信フォーマット (Unity側 DoSomething.cs と対応):
//   81個の 0/1 をタブ区切りで1行、最後に改行。9600bps、100msごと。
//   並び順は z=段1..9 の各段で x=筋1..9 (1個目=(1,1,1)、10個目=(1,1,2))。
//   1 = そのマスに駒(磁石)を検知。
//
// 配線の想定 (要調整):
//   アナログマルチプレクサ CD74HC4067 を6個使う (16ch x 6 = 96ch >= 81)。
//   セレクトピン S0〜S3 は全マルチプレクサ共通で D2〜D5、
//   SIG ピンはマルチプレクサごとに A0〜A5、EN ピンは GND。
//   センサ番号 i (0〜80) は マルチプレクサ i/16 のチャンネル i%16 につなぐ。
//
// しきい値 THRESHOLD はセンサと磁石の距離で変わるので必ず調整すること。
// まず Serial.println(analogRead(A0)) などで生の値をシリアルモニタで確認し、
// 駒なし/駒ありの中間あたりに設定する。磁石を近づけて値が上がるタイプなら
// 下の比較 (value < THRESHOLD) を (value > THRESHOLD) に変える。

const int SELECT_PINS[4] = {2, 3, 4, 5};      // S0, S1, S2, S3 (共通)
const int SIG_PINS[6] = {A0, A1, A2, A3, A4, A5}; // マルチプレクサごとのSIG
const int SENSOR_COUNT = 81;                   // 9x9
const int THRESHOLD = 400;                     // 要調整 (0〜1023)
const int LED_PIN = 13;

void setup() {
  Serial.begin(9600);
  for (int i = 0; i < 4; i++) pinMode(SELECT_PINS[i], OUTPUT);
  pinMode(LED_PIN, OUTPUT);
}

// センサ i のアナログ値を読む
int readSensor(int i) {
  int mux = i / 16;
  int ch = i % 16;
  for (int b = 0; b < 4; b++) {
    digitalWrite(SELECT_PINS[b], (ch >> b) & 1);
  }
  delayMicroseconds(50); // チャンネル切替の安定待ち
  return analogRead(SIG_PINS[mux]);
}

void loop() {
  // Unityからの受信 ('1'/'0' でLED点灯/消灯。動作確認用)
  if (Serial.available()) {
    char mode = Serial.read();
    if (mode == '1') digitalWrite(LED_PIN, HIGH);
    else if (mode == '0') digitalWrite(LED_PIN, LOW);
  }

  // 81マス分をタブ区切りで送信
  for (int i = 0; i < SENSOR_COUNT; i++) {
    int value = readSensor(i);
    int detected = (value < THRESHOLD) ? 1 : 0; // 要調整: 上がるタイプは > に
    if (i > 0) Serial.print("\t");
    Serial.print(detected);
  }
  Serial.println();

  delay(100);
}
