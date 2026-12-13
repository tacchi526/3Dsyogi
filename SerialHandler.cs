// SerialHandler.cs — UnityとArduinoのシリアル通信
// Qiita記事「UnityとArduinoをシリアル通信」の方式 (SerialPort + 別スレッド受信) を
// Unity 6 向けに調整したもの。受信は1行単位で、Update() で OnDataReceived を発火する。
//
// System.IO.Ports.SerialPort を使うには、
// Edit > Project Settings > Player > Other Settings > Configuration の
// Api Compatibility Level を「.NET Framework」にする必要がある。
// (.NET Standard 2.1 のままだとコンパイルエラーになる。記事の「.NET 2.0」は旧名)
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Threading;

public class SerialHandler: MonoBehaviour
{
public delegate void SerialDataReceivedEventHandler(string message);
public event SerialDataReceivedEventHandler OnDataReceived;

public string portName = "COM3"; // Windows例: COM3 / Mac例: /dev/tty.usbmodemXXXX
public int baudRate = 9600;

SerialPort serialPort;
Thread thread;
volatile bool isRunning;
readonly Queue<string> received = new Queue<string>();
readonly object receivedLock = new object();

public bool IsOpen { get { return serialPort!= null && serialPort.IsOpen;}}

public static string[] GetPortNames()
{
try { return SerialPort.GetPortNames();}
catch { return new string[0];}
}

// ポートを開く。成功したら null、失敗したらエラーメッセージを返す。
public string Open(string port, int baud)
{
Close();
portName = port;
baudRate = baud;
try
{
serialPort = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One);
serialPort.NewLine = "\n";
serialPort.ReadTimeout = 500; // スレッドを止められるよう短めに
serialPort.Open();
}
catch (Exception e)
{
serialPort = null;
return e.Message;
}
isRunning = true;
thread = new Thread(ReadLoop);
thread.IsBackground = true;
thread.Start();
return null;
}

// 別スレッド: 1行受信するたびにキューへ入れる (UnityのAPIはここでは触らない)
void ReadLoop()
{
while (isRunning && serialPort!= null && serialPort.IsOpen)
{
try
{
string line = serialPort.ReadLine();
if (line == null) continue;
lock (receivedLock) received.Enqueue(line.Trim());
}
catch (TimeoutException)
{
// データが来ていないだけ。ループ継続
}
catch (Exception e)
{
if (isRunning) Debug.LogWarning("Serial read: " + e.Message);
break;
}
}
}

// メインスレッド: キューに溜まった行をイベントで渡す
void Update()
{
while (true)
{
string msg = null;
lock (receivedLock)
{
if (received.Count > 0) msg = received.Dequeue();
}
if (msg == null) break;
if (OnDataReceived!= null) OnDataReceived(msg);
}
}

public void Write(string message)
{
if (!IsOpen) return;
try { serialPort.Write(message);}
catch (Exception e) { Debug.LogWarning("Serial write: " + e.Message);}
}

public void Close()
{
isRunning = false;
if (thread!= null && thread.IsAlive) thread.Join(600);
thread = null;
if (serialPort!= null)
{
try { if (serialPort.IsOpen) serialPort.Close();} catch {}
serialPort.Dispose();
serialPort = null;
}
}

void OnDestroy() { Close();}
}
