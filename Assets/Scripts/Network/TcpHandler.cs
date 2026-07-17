using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LitJson;
using Network;
using UnityEngine;

namespace Robot
{
    public class TcpHandler : MonoBehaviour
    {
        public const string Tag = ">>Tcp ";
        public const int RECEIVE_TIME_OUT_DEFAULT = 25000;
        public const int BUFFER_LEN = 1024 * 63;
        public const int TCP_PORT = 63901;
        public const string USB_ADB_ADDRESS = "127.0.0.1";

        public delegate void ReceiveFunctionMsg(string functionName, string value);

        public delegate void ReceiveMassage(NetPacket packet);

        public static event ReceiveMassage ReceiveEvent;
        public static event ReceiveFunctionMsg ReceiveFunctionEvent;

        public static bool SendTrackingData = false;
        private readonly object _socketLock = new object();
        private ConcurrentQueue<NetPacket> _receivePackages = new ConcurrentQueue<NetPacket>();
        private static ConcurrentQueue<SendData> _sendDatas = new ConcurrentQueue<SendData>();

        private Socket _socket;
        private SocketState _state = SocketState.NONE;

        private bool _connectInited = false;
        private static string _address = "127.0.0.1"; // PC IP Address
        private int _port = 8888; //PC Port
        private int _sendTimeout = 15000; // timeout
        private Thread _sendThread;
        private string _appVersion = "";
        private string _deviceSN = "";
        private JsonData _trackingJsonData = new JsonData();
        private JsonData _sendJson = new JsonData();
        private TrackingData _trackingData = new TrackingData();
        private ConcurrentQueue<string> _sendTrackingMsg = new ConcurrentQueue<string>();
        private float _lastHeardSend = 0;
        private float _lastReconnectTime = 0;
        private bool _reconnectEnable = false;

        private void Awake()
        {
            _appVersion = Application.version;
            _sendThread = new Thread(OnSendThread);
        }

        public SocketState State
        {
            get { return _state; }
            set { _state = value; }
        }

        public string ConnectErrorInfo { get; private set; }

        public static string GetTargetIP
        {
            get { return _address; }
        }

        public ConnectionTransport Transport { get; private set; } = ConnectionTransport.Wifi;

        public void Connect(string address)
        {
            ConnectionTransport transport = address == USB_ADB_ADDRESS
                ? ConnectionTransport.UsbAdb
                : ConnectionTransport.Wifi;
            Connect(address, transport);
        }

        public void ConnectUsb()
        {
            Connect(USB_ADB_ADDRESS, ConnectionTransport.UsbAdb);
        }

        public void Connect(string address, ConnectionTransport transport)
        {
            LogWindow.Info($"Attempting to connect over {transport} to {address}:{TCP_PORT}");
            _address = address;
            Transport = transport;
            _reconnectEnable = true;
            Connect();
        }

        private void Connect()
        {
            _port = TCP_PORT;
            _state = SocketState.CREATE;
            ConnectErrorInfo = "";
            Debug.Log(string.Format(Tag + "connect to server: ip {0}port: {1}", _address, _port.ToString()));
            IPAddress ia = IPAddress.Parse(_address);
            try
            {
                if (_state != SocketState.CLOSE)
                {
                    Close();
                }

                Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                socket.Blocking = true;
                socket.SendTimeout = _sendTimeout;
                socket.NoDelay = true;
                socket.ReceiveTimeout = RECEIVE_TIME_OUT_DEFAULT;

                lock (_socketLock)
                {
                    _socket = socket;
                    _state = SocketState.CONNECTING;
                }
                socket.BeginConnect(ia, _port, ConnectCallback, socket);
            }
            catch (SocketException e)
            {
                _state = SocketState.CONNECT_ERROR;
                ConnectErrorInfo = e.Message;
                LogWindow.Error($"TCP connection failed: {e.Message}");
                Debug.LogError(Tag + "Connection failed: " + e.Message);
            }
        }

        private void ConnectCallback(IAsyncResult async)
        {
            try
            {
                Socket socket = (Socket)async.AsyncState;
                if (!IsCurrentSocket(socket))
                {
                    CloseSocket(socket);
                    return;
                }
                if (socket.Connected)
                {
                    _reconnectEnable = true;
                    socket.EndConnect(async);
                    _state = SocketState.WORKING;
                    LogWindow.Info("TCP socket connection established successfully");

                    if (_sendThread.ThreadState == ThreadState.Unstarted)
                    {
                        _sendThread.Start();
                    }

                    _connectInited = false;
                    ReceiveState receiveState = new ReceiveState(socket, new ByteBuffer(BUFFER_LEN));
                    BeginReceive(receiveState);
                    if (!string.IsNullOrEmpty(_deviceSN))
                    {
                        ConnectInit();
                    }

                    Debug.Log(Tag + "Socket Connected!  ");
                }
                else
                {
                    _state = SocketState.CONNECT_ERROR;
                    ConnectErrorInfo = "connect error";
                    LogWindow.Error("TCP connection failed - socket not connected");
                    Debug.LogError(Tag + "connect Error");
                }
            }
            catch (Exception e)
            {
                ConnectErrorInfo = e.ToString();
                LogWindow.Error($"TCP connection exception: {e.Message}");
                Debug.LogError(Tag + "Connect error,Exception " + e);
                Socket socket = (Socket)async.AsyncState;
                if (IsCurrentSocket(socket))
                {
                    Close(socket);
                    _state = SocketState.CONNECT_ERROR;
                }
                else
                {
                    CloseSocket(socket);
                }
            }
        }

        private void ConnectInit()
        {
            LogWindow.Info($"Initializing connection with device SN: {_deviceSN}");
            Debug.Log("ConnectInit deviceSN:" + _deviceSN);
            Send(NetCMD.PACKET_CCMD_CONNECT, _deviceSN + "|-1");
            Send(NetCMD.PACKET_CCMD_SEND_VERSION, _deviceSN + "|1.0|" + _appVersion);
        }

        public void SetDeviceSn(string sn)
        {
            _deviceSN = sn;
            if (_state == SocketState.WORKING)
            {
                ConnectInit();
            }
        }

        private void OnDataReceived(IAsyncResult ar)
        {
            ReceiveState receiveState = (ReceiveState)ar.AsyncState;
            Socket socket = receiveState.Socket;
            ByteBuffer receiveBuffer = receiveState.Buffer;
            if (_state != SocketState.WORKING || !IsCurrentSocket(socket))
            {
                return;
            }

            try
            {
                int bytesRead = socket.EndReceive(ar);
                if (bytesRead > 0)
                {
                    receiveBuffer.AddWriteIndex(bytesRead);
                    bool msgEnough;
                    do
                    {
                        msgEnough = PackageHandle.Unpack(receiveBuffer, out var package);
                        if (msgEnough)
                        {
                            if (package.Cmd == NetCMD.PACKET_CMD_FROM_CONTROLLER_COMMON_FUNCTION)
                            {
                                Debug.Log("receive function:" + package.ToString());
                                if (package.ToString().Contains("timeTest"))
                                {
                                    Send(NetCMD.PACKET_CCMD_TO_CONTROLLER_FUNCTION, "timeTest");
                                }
                            }

                            _receivePackages.Enqueue(package);
                        }
                    } while (msgEnough);

                    receiveBuffer.RemoveReadedBytes();

                    // Continue receiving data
                    BeginReceive(receiveState);
                }
                else
                {
                    LogWindow.Warn("TCP client disconnected - no data received");
                    Debug.Log("Client disconnected.");
                    Close(socket);
                }
            }
            catch (Exception ex)
            {
                LogWindow.Error($"TCP data receive error: {ex.Message}");
                Debug.LogError($"Error: {ex.Message}");
                Close(socket);
            }
        }

        private void BeginReceive(ReceiveState receiveState)
        {
            ByteBuffer buffer = receiveState.Buffer;
            receiveState.Socket.BeginReceive(buffer.data, buffer.GetReadableCount(),
                buffer.GetRemainCapacity(), SocketFlags.None, OnDataReceived, receiveState);
        }

        private static JsonData _functionJson = new JsonData();

        public static void SendFunctionValue(string function, string value)
        {
            _functionJson["functionName"] = function;
            _functionJson["value"] = value;

            Send(NetCMD.PACKET_CCMD_TO_CONTROLLER_FUNCTION, _functionJson.ToJson());
        }


        public static void Send(byte cmd, string msg)
        {
            _sendDatas.Enqueue(new SendData(cmd, Encoding.UTF8.GetBytes(msg)));
        }

        public static void SendCustomData(byte[] msg)
        {
            _sendDatas.Enqueue(new SendData(NetCMD.PACKET_CMD_CUSTOM_TO_PC, msg));
        }


        private void Update()
        {
            if (SendTrackingData)
            {
                if (_sendTrackingMsg.Count < 2)
                {
                    _trackingData.Get(ref _trackingJsonData);
                    _sendTrackingMsg.Enqueue(_trackingJsonData.ToJson());
                }
            }

            if (State == SocketState.WORKING)
            {
                //heartbeat
                if (_deviceSN != null)
                {
                    if (Time.time - _lastHeardSend > 10)
                    {
                        _lastHeardSend = Time.time;
                        Send(NetCMD.PACKET_CCMD_CLIENT_HEARTBEAT, _deviceSN);
                    }
                }
            }

            if (_reconnectEnable)
            {
                if (State == SocketState.CLOSE || State == SocketState.CONNECT_ERROR)
                {
                    if (!string.IsNullOrEmpty(_address))
                    {
                        if (Time.time - _lastReconnectTime > 2)
                        {
                            Reconnect();
                            _lastReconnectTime = Time.time;
                        }
                    }
                }
            }

            ReceivePacketHandle();
        }

        private void ReceivePacketHandle()
        {
            while (_receivePackages.TryDequeue(out NetPacket packet))
            {
                try
                {
                    if (packet.Cmd == NetCMD.PACKET_CMD_FROM_CONTROLLER_COMMON_FUNCTION)
                    {
                        string content = packet.ToString();
                        if (string.IsNullOrEmpty(content))
                        {
                            continue;
                        }

                        JsonData json = JsonMapper.ToObject(content);
                        if (!json.ContainsKey("functionName") || !json.ContainsKey("value"))
                        {
                            continue;
                        }

                        string functionName = json["functionName"].ToString();
                        Debug.Log("Receive functionName:" + functionName);
                        if (ReceiveFunctionEvent != null)
                        {
                            ReceiveFunctionEvent.Invoke(functionName, json["value"].ToString());
                        }
                    }
                    else
                    {
                        if (ReceiveEvent != null)
                        {
                            ReceiveEvent.Invoke(packet);
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("ReceivePacketHandle Exception:" + e.ToString());
                }
            }
        }


        public void Reconnect()
        {
            LogWindow.Info($"Attempting to reconnect to TCP server over {Transport}");
            Connect();
        }

        public void Disconnect()
        {
            _reconnectEnable = false;
            Close();
        }


        private void OnSendThread()
        {
            while (_state != SocketState.DESTROY)
            {
                if (_state != SocketState.WORKING)
                {
                    Thread.Sleep(100);
                    continue;
                }

                Socket socket = GetCurrentSocket();
                try
                {
                    SocketError socketError = SocketError.Success;
                    if (socket != null && socket.Connected)
                    {
                        //Sending general messages
                        while (_sendDatas.TryDequeue(out SendData sendData))
                        {
                            byte[] data = PackageHandle.Pack(sendData.Cmd, sendData.Content);

                            int totalBytes = data.Length;
                            int bytesSent = 0;
                            while (bytesSent < totalBytes)
                            {
                                int remainingBytes = totalBytes - bytesSent;
                                bytesSent += socket.Send(data, bytesSent, remainingBytes,
                                    SocketFlags.None,
                                    out socketError);
                                if (socketError == SocketError.Success)
                                {
                                    if (sendData.Cmd == NetCMD.PACKET_CCMD_SEND_VERSION)
                                    {
                                        //This message has been successfully sent, indicating the establishment of communication with the PC side
                                        LogWindow.Info("PC connection established - version packet sent successfully");
                                        Debug.Log("pc connected !");
                                        _connectInited = true;
                                    }
                                }
                                else
                                {
                                    break;
                                }
                            }

                            if (socketError != SocketError.Success)
                            {
                                LogWindow.Error($"TCP send error: {socketError}");
                                Debug.LogError(Tag + "send SocketError:" + socketError);
                                Close(socket);
                                break;
                            }
                        }

                        //Tracking data transmission
                        if (_connectInited && SendTrackingData)
                        {
                            if (_sendTrackingMsg.Count > 0)
                            {
                                _sendTrackingMsg.TryDequeue(out var msg);
                                //Display the frequency of tracking data occurrence
                                FPSDisplay.UpdateTime();
                                _sendJson["functionName"] = "Tracking";
                                _sendJson["value"] = msg;

                                byte[] data = PackageHandle.Pack(NetCMD.PACKET_CCMD_TO_CONTROLLER_FUNCTION,
                                    Encoding.UTF8.GetBytes(_sendJson.ToJson()));

                                int res = socket.Send(data, 0, data.Length, SocketFlags.None,
                                    out socketError);
                                if (res < data.Length)
                                {
                                    Debug.LogWarning(Tag + "Incomplete data occurrence!");
                                }


                                if (socketError != SocketError.Success)
                                {
                                    LogWindow.Error($"TCP tracking data send error: {socketError}");
                                    Debug.LogError(Tag + "SocketError:" + socketError);
                                    Close(socket);
                                    continue;
                                }
                            }
                        }
                        else
                        {
                            Thread.Sleep(14);
                        }
                    }
                    else
                    {
                        Close(socket);
                    }
                }
                catch (Exception e)
                {
                    LogWindow.Error($"TCP send thread error: {e.Message}");
                    Debug.LogError(Tag + "Error OnSendThread:" + e);
                    Close(socket);
                }
            }
        }

        private void OnDestroy()
        {
            if (_state != SocketState.CLOSE)
            {
                Close();
            }

            _state = SocketState.DESTROY;
        }

        public void Close()
        {
            Close(null);
        }

        private void Close(Socket expectedSocket)
        {
            LogWindow.Info("Closing TCP connection");
            Debug.Log(Tag + "Close:");
            Socket socketToClose;
            lock (_socketLock)
            {
                if (expectedSocket != null && !ReferenceEquals(_socket, expectedSocket))
                {
                    return;
                }
                socketToClose = _socket;
                _socket = null;
                _state = SocketState.CLOSE;
                _connectInited = false;
            }

            while (_receivePackages.TryDequeue(out _))
            {
            }

            CloseSocket(socketToClose);
        }

        private Socket GetCurrentSocket()
        {
            lock (_socketLock)
            {
                return _socket;
            }
        }

        private bool IsCurrentSocket(Socket socket)
        {
            lock (_socketLock)
            {
                return ReferenceEquals(_socket, socket);
            }
        }

        private static void CloseSocket(Socket socket)
        {
            if (socket == null)
            {
                return;
            }
            try
            {
                socket.Shutdown(SocketShutdown.Both);
            }
            catch (Exception)
            {
                // A replaced or failed socket may already be closed.
            }
            try
            {
                socket.Close();
            }
            catch (Exception e)
            {
                LogWindow.Error($"TCP socket cleanup error: {e.Message}");
                Debug.LogError(Tag + "Clear Error:" + e);
            }
        }


        struct SendData
        {
            public byte Cmd;
            public byte[] Content;

            public SendData(byte cmd, byte[] content)
            {
                Cmd = cmd;
                Content = content;
            }
        }

        private sealed class ReceiveState
        {
            public readonly Socket Socket;
            public readonly ByteBuffer Buffer;

            public ReceiveState(Socket socket, ByteBuffer buffer)
            {
                Socket = socket;
                Buffer = buffer;
            }
        }
    }

    public enum SocketState : int
    {
        NONE,
        CREATE,
        CONNECTING,
        WORKING,
        CLOSE,
        CONNECT_ERROR,
        DESTROY,
    }

    public enum ConnectionTransport : int
    {
        Wifi,
        UsbAdb,
    }
}
