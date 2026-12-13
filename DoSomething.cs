// DoSomething.cs — Arduinoから届いたセンサ状態を解釈して盤に表示する
// Qiita記事「UnityとArduinoをシリアル通信」のDoSomething役。
// SerialHandlerが運んできた文字列を OnDataReceived で受け取る。
//
// 受信フォーマット (1行、タブ区切り。カンマ・空白区切りでも可):
//   81個の 0/1  … 高さ1の層の9x9。並び順は z=段1..9 の各段で x=筋1..9
//   729個の 0/1 … 9層分。y=高さ1..9 の各層で上と同じ並び
//   4個 (x y z v) … 1マスだけ更新。x,y,z は 1〜9、v は 0/1
// 1 = そのマスに駒を検知。検知したマスは水色の丸で表示する。
using UnityEngine;
using System;

public class DoSomething : MonoBehaviour
{
    // 先ほど作成したクラス
    // (記事ではInspectorで割り当てるが、このプロジェクトは全部コード生成なので
    //  Awakeで自分で作って割り当てる)
    public SerialHandler serialHandler;

    public BoardManager board;
    public Action<string> onStatus; // 画面の状態表示用

    readonly bool[,,] sensor = new bool[9, 9, 9]; // [x,y,z] 内部0..8
    int receivedCount;

    void Awake()
    {
        serialHandler = gameObject.AddComponent<SerialHandler>();
    }

    void Start()
    {
        // 信号を受信したときに、そのメッセージの処理を行う
        serialHandler.OnDataReceived += OnDataReceived;
    }

    public bool IsConnected { get { return serialHandler != null && serialHandler.IsOpen; } }

    // 画面の「接続」ボタンから呼ばれる
    public void Connect(string port, int baud)
    {
        string err = serialHandler.Open(port, baud);
        if (err != null)
        {
            SetStatus("接続失敗: " + err);
        }
        else
        {
            receivedCount = 0;
            SetStatus(port + " 接続中… データ待ち");
        }
    }

    public void Disconnect()
    {
        serialHandler.Close();
        if (board != null) board.ClearSensorState();
        SetStatus("未接続");
    }

    void SetStatus(string s)
    {
        if (onStatus != null) onStatus(s);
    }

    // 受信した信号(message)に対する処理
    void OnDataReceived(string message)
    {
        var data = message.Split(
            new char[] { '\t', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (data.Length == 81 || data.Length == 729)
        {
            int layers = data.Length / 81; // 81個なら1層、729個なら9層
            for (int y = 0; y < 9; y++)
                for (int z = 0; z < 9; z++)
                    for (int x = 0; x < 9; x++)
                    {
                        if (y < layers)
                        {
                            int idx = (y * 9 + z) * 9 + x;
                            sensor[x, y, z] = data[idx] == "1";
                        }
                        else
                        {
                            sensor[x, y, z] = false;
                        }
                    }
            receivedCount++;
            if (board != null) board.ShowSensorState(sensor);
            if (receivedCount % 10 == 1)
                SetStatus(serialHandler.portName + " 受信中 (" + receivedCount + "回)");
        }
        else if (data.Length == 4)
        {
            int x, y, z, v;
            if (int.TryParse(data[0], out x) && int.TryParse(data[1], out y) &&
                int.TryParse(data[2], out z) && int.TryParse(data[3], out v) &&
                x >= 1 && x <= 9 && y >= 1 && y <= 9 && z >= 1 && z <= 9)
            {
                sensor[x - 1, y - 1, z - 1] = v != 0;
                receivedCount++;
                if (board != null) board.ShowSensorState(sensor);
                if (receivedCount % 10 == 1)
                    SetStatus(serialHandler.portName + " 受信中 (" + receivedCount + "回)");
            }
        }
        // それ以外の行は無視する (Arduino側のデバッグ出力など)
    }
}
