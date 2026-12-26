# Local UDP delay relay for latency testing: client -> 127.0.0.1:ListenPort -> 127.0.0.1:TargetPort.
# Holds every datagram for OneWayMs in each direction (so the round trip grows by 2x).
# Loopback only, no admin rights or driver needed. Runs until its process is stopped.
#
# Used by run-autotest.ps1 -LatencyMs. Keep this file PURE ASCII.

param(
    [int]$ListenPort = 7891,
    [int]$TargetPort = 7890,
    [int]$OneWayMs = 100
)

$ErrorActionPreference = "Stop"

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

public static class UdpDelayRelay
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

    class Held { public long Due; public byte[] Data; public Socket From; public EndPoint To; }

    static readonly Queue<Held> queue = new Queue<Held>();
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static readonly Dictionary<string, Socket> upstreams = new Dictionary<string, Socket>();

    static Socket Open(int port)
    {
        Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.IOControl(-1744830452, new byte[4], null); // SIO_UDP_CONNRESET off: a closed peer must not kill the relay
        s.ReceiveBufferSize = 1 << 20;
        s.Bind(new IPEndPoint(IPAddress.Loopback, port));
        return s;
    }

    static void Hold(byte[] buf, int n, Socket from, EndPoint to, int delayMs)
    {
        byte[] copy = new byte[n];
        Buffer.BlockCopy(buf, 0, copy, 0, n);
        Held h = new Held();
        h.Data = copy; h.From = from; h.To = to;
        lock (queue) { h.Due = clock.ElapsedMilliseconds + delayMs; queue.Enqueue(h); }
    }

    static void Start(ThreadStart body)
    {
        Thread t = new Thread(body);
        t.IsBackground = true;
        t.Start();
    }

    public static void Run(int listenPort, int targetPort, int delayMs)
    {
        timeBeginPeriod(1);
        Socket listen = Open(listenPort);
        EndPoint target = new IPEndPoint(IPAddress.Loopback, targetPort);

        Start(delegate
        {
            byte[] buf = new byte[65536];
            while (true)
            {
                EndPoint client = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try { n = listen.ReceiveFrom(buf, ref client); } catch (SocketException) { continue; }
                Socket up;
                string key = client.ToString();
                if (!upstreams.TryGetValue(key, out up))
                {
                    up = Open(0);
                    upstreams[key] = up;
                    Socket upstream = up;
                    EndPoint owner = client;
                    Start(delegate
                    {
                        byte[] back = new byte[65536];
                        while (true)
                        {
                            EndPoint src = new IPEndPoint(IPAddress.Any, 0);
                            int m;
                            try { m = upstream.ReceiveFrom(back, ref src); } catch (SocketException) { continue; }
                            Hold(back, m, listen, owner, delayMs);
                        }
                    });
                }
                Hold(buf, n, up, target, delayMs);
            }
        });

        while (true)
        {
            Held h = null;
            lock (queue)
            {
                if (queue.Count > 0 && queue.Peek().Due <= clock.ElapsedMilliseconds) h = queue.Dequeue();
            }
            if (h == null) { Thread.Sleep(1); continue; }
            try { h.From.SendTo(h.Data, h.To); } catch (SocketException) { }
        }
    }
}
"@

[UdpDelayRelay]::Run($ListenPort, $TargetPort, $OneWayMs)
