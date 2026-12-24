using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAuth
{
    class AdapterHttpRegression
    {
        static HttpResult RunSingleResponse(byte[] rawResponse, CancellationToken token = default(CancellationToken), bool stall = false)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Factory.StartNew(delegate
            {
                try
                {
                    using (var client = listener.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    {
                        var buf = new byte[1024];
                        stream.ReadTimeout = 1000;
                        try { stream.Read(buf, 0, buf.Length); } catch (Exception) { }
                        if (stall)
                        {
                            Thread.Sleep(2500);
                            return;
                        }
                        stream.Write(rawResponse, 0, rawResponse.Length);
                        stream.Flush();
                    }
                }
                catch (Exception) { }
                finally { try { listener.Stop(); } catch (Exception) { } }
            }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);

            var adapter = new Adapter { Name = "LoopbackTest", Ip = "127.0.0.1", Index = 0 };
            var res = Portal.HttpOnAdapter("http://127.0.0.1:" + port + "/test", "GET", null, adapter, 3000, "http://10.1.1.10/a79.htm", token);
            try { server.Wait(1500); } catch (Exception) { }
            return res;
        }

        static byte[] GzipBytes(byte[] plain)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionMode.Compress, true))
                    gz.Write(plain, 0, plain.Length);
                return ms.ToArray();
            }
        }

        static int Main()
        {
            try
            {
                byte[] gbkBody = Portal.Gbk.GetBytes("Dr.COMWebLoginID_1.htm 校园网已认证");
                byte[] plainResp = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + gbkBody.Length + "\r\n\r\n");
                var ms1 = new MemoryStream();
                ms1.Write(plainResp, 0, plainResp.Length);
                ms1.Write(gbkBody, 0, gbkBody.Length);
                var r1 = RunSingleResponse(ms1.ToArray());
                if (!r1.Ok || r1.Code != 200 || !r1.Body.Contains("校园网已认证"))
                    throw new Exception("plain HTTP/1.1 response failed: " + r1.Error);

                byte[] chunkedResp = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n" +
                    "5\r\nhello\r\n6\r\n world\r\n0\r\n\r\n");
                var r2 = RunSingleResponse(chunkedResp);
                if (!r2.Ok || r2.Code != 200 || r2.Body != "hello world")
                    throw new Exception("chunked HTTP/1.1 response failed: " + r2.Body + " / " + r2.Error);

                byte[] gzPayload = GzipBytes(Portal.Gbk.GetBytes("campus_cb({\"result\":\"1\"})"));
                byte[] gzHeader = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Encoding: gzip\r\nContent-Length: " + gzPayload.Length + "\r\n\r\n");
                var ms3 = new MemoryStream();
                ms3.Write(gzHeader, 0, gzHeader.Length);
                ms3.Write(gzPayload, 0, gzPayload.Length);
                var r3 = RunSingleResponse(ms3.ToArray());
                if (!r3.Ok || r3.Code != 200 || !r3.Body.Contains("\"result\":\"1\""))
                    throw new Exception("gzip HTTP/1.1 response failed: " + r3.Error);

                byte[] tooLargeHeader = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Length: " + (Portal.MaxHttpResponseBytes + 1) + "\r\n\r\n");
                var r4 = RunSingleResponse(tooLargeHeader);
                if (r4.Ok || r4.Error != "ResponseTooLarge")
                    throw new Exception("oversized response was not rejected: " + r4.Error);

                using (var cts = new CancellationTokenSource())
                {
                    cts.CancelAfter(120);
                    var r5 = RunSingleResponse(new byte[0], cts.Token, true);
                    if (r5.Ok || r5.Error != "Cancelled")
                        throw new Exception("cancelled adapter HTTP did not stop promptly: " + r5.Error);
                }

                Console.WriteLine("PASS adapter-bound socket HTTP (plain, chunked, gzip, size cap, cancellation)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
