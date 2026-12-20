using System;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Scripts.VecEnv.Protocol;
using UnityEngine;

namespace Scripts.VecEnv.Networking.Http
{
    public sealed class HttpTransport : Transport
    {
        public const string Name = "http";

        private const string InitializeEndpoint = "initialize";
        private const string ResetEndpoint = "reset";
        private const string StepEndpoint = "step";
        private static readonly string[] Endpoints = { InitializeEndpoint, ResetEndpoint, StepEndpoint };
        private static readonly string[] Hosts = { "localhost", "127.0.0.1" };
        private static readonly TimeSpan ResultTimeout = TimeSpan.FromSeconds(30);

        private readonly IMessageSerializer _serializer;
        private readonly HttpListener _listener;
        private readonly Thread _listenerThread;

        public HttpTransport(IMessageSerializer serializer, int port)
        {
            _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            _listener = StartListener(port);
            _listenerThread = new Thread(ServeUntilStopped);
            _listenerThread.Start();

            Debug.Log($"Communication server listening at http://localhost:{port}/");
        }

        protected override void StopReceiving()
        {
            IgnoreTeardownErrors(() => _listener.Stop());
            if (_listenerThread.IsAlive && Thread.CurrentThread != _listenerThread)
            {
                IgnoreTeardownErrors(() => _listenerThread.Join());
            }

            IgnoreTeardownErrors(() => _listener.Close());
        }

        private static HttpListener StartListener(int port)
        {
            var listener = new HttpListener { AuthenticationSchemes = AuthenticationSchemes.Anonymous };
            try
            {
                foreach (var host in Hosts)
                {
                    foreach (var endpoint in Endpoints)
                    {
                        listener.Prefixes.Add($"http://{host}:{port}/{endpoint}/");
                    }
                }

                listener.Start();
                return listener;
            }
            catch
            {
                listener.Close();
                throw;
            }
        }

        private void ServeUntilStopped()
        {
            while (!IsDisposed)
            {
                HttpListenerContext context = null;
                try
                {
                    context = _listener.GetContext();
                    ServeAsync(context).GetAwaiter().GetResult();
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception e)
                {
                    Debug.LogError(e);
                    IgnoreTeardownErrors(() => context?.Response.Close());
                }
            }
        }

        private async Task ServeAsync(HttpListenerContext context)
        {
            try
            {
                if (context.Request.HttpMethod != "POST")
                {
                    context.Response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    return;
                }

                var body = context.Request.InputStream;
                switch (EndpointOf(context.Request.Url))
                {
                    case InitializeEndpoint:
                        await RespondWhenCompleted(context, InitializeEndpoint, SubmitInitialize(_serializer.DeserializeInitializeRequest(body)), _serializer.SerializeInitializeResponse);
                        break;
                    case ResetEndpoint:
                        await RespondWhenCompleted(context, ResetEndpoint, SubmitReset(_serializer.DeserializeResetRequest(body)), _serializer.SerializeResetResponse);
                        break;
                    case StepEndpoint:
                        await RespondWhenCompleted(context, StepEndpoint, SubmitStep(_serializer.DeserializeStepRequest(body)), _serializer.SerializeStepResponse);
                        break;
                    default:
                        context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                        break;
                }
            }
            catch (ProtocolMismatchException e)
            {
                Debug.LogError(e.Message);
                IgnoreTeardownErrors(() => WriteText(context, HttpStatusCode.BadRequest, e.Message));
            }
            catch (Exception e)
            {
                Debug.LogError(e);
                IgnoreTeardownErrors(() => context.Response.StatusCode = (int)HttpStatusCode.InternalServerError);
            }
            finally
            {
                IgnoreTeardownErrors(() =>
                {
                    if (context.Response.StatusCode != (int)HttpStatusCode.OK) Debug.Log("Closed request with response code " + context.Response.StatusCode);
                    context.Response.Close();
                });
            }
        }

        private async Task RespondWhenCompleted<TResult>(
            HttpListenerContext context,
            string endpoint,
            Task<TResult> pendingResult,
            Func<TResult, ISerializedMessage> serialize)
        {
            if (await Task.WhenAny(pendingResult, Task.Delay(ResultTimeout)) != pendingResult)
            {
                var timeoutMessage = $"No {endpoint} result produced before timeout";
                Debug.LogWarning(timeoutMessage);
                WriteText(context, HttpStatusCode.InternalServerError, timeoutMessage);
                return;
            }

            var message = serialize(await pendingResult);
            context.Response.ContentType = _serializer.ContentType;
            context.Response.ContentLength64 = message.Length;
            context.Response.StatusCode = (int)HttpStatusCode.OK;
            message.WriteTo(context.Response.OutputStream);
            await context.Response.OutputStream.FlushAsync();
        }

        private static string EndpointOf(Uri url)
        {
            return url.AbsolutePath.Trim('/').ToLowerInvariant();
        }

        private static void WriteText(HttpListenerContext context, HttpStatusCode status, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "text/plain";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        }

        private static void IgnoreTeardownErrors(System.Action action)
        {
            try
            {
                action();
            }
            catch
            {
            }
        }
    }
}
