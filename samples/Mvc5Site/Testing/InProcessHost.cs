using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web;
using System.Web.Hosting;
using System.Web.Optimization;
using DragonBundles;

namespace Mvc5Site.Testing
{
    /// <summary>
    /// Runs this site on the real System.Web pipeline inside the test process, with no IIS: create it with
    /// <c>ApplicationHost.CreateApplicationHost(typeof(InProcessHost), "/", sitePath)</c> and send requests through
    /// <see cref="Get"/>. Lives in the site's own assembly because ASP.NET loads it from the site's <c>bin</c>.
    /// Test-only; see docs/testing.md.
    /// </summary>
    [SuppressMessage("Performance", "CA1822", Justification = "Called through a cross-AppDomain proxy, which needs instance members.")]
    public sealed class InProcessHost : MarshalByRefObject
    {
        // The host lives in another AppDomain; keep the remoting proxy alive for the whole test run.
        public override object InitializeLifetimeService() => null;

        /// <summary>Processes one GET request and returns what the client would receive.</summary>
        public HostResponse Get(string pathAndQuery)
        {
            string path = pathAndQuery.TrimStart('/');
            string query = string.Empty;
            int q = path.IndexOf('?');
            if (q >= 0)
            {
                query = path.Substring(q + 1);
                path = path.Substring(0, q);
            }

            using (CapturingWorkerRequest request = new CapturingWorkerRequest(path, query))
            {
                HttpRuntime.ProcessRequest(request);
                if (!request.Done.Wait(TimeSpan.FromSeconds(60)))
                {
                    throw new TimeoutException("Request did not complete: " + pathAndQuery);
                }

                return request.ToResponse();
            }
        }

        /// <summary>
        /// Appends a counting transform to the bundle at <paramref name="bundleVirtualPath"/> and evicts its cached
        /// response, so the next build of the bundle is counted from zero. Call after the first request (the
        /// application must have started so the bundle is registered).
        /// </summary>
        public void StartCountingBuilds(string bundleVirtualPath)
        {
            Bundle bundle = BundleTable.Bundles.GetBundleFor(bundleVirtualPath);
            if (bundle == null)
            {
                throw new InvalidOperationException("No bundle at " + bundleVirtualPath);
            }

            if (!bundle.Transforms.OfType<CountingTransform>().Any())
            {
                bundle.Transforms.Add(new CountingTransform());
            }

            CountingTransform.Reset(bundleVirtualPath);

            // System.Web.Optimization caches bundle responses in the ASP.NET cache under a key that contains the
            // bundle's virtual path; evict it so the next request rebuilds.
            string relative = VirtualPathUtility.ToAppRelative(bundleVirtualPath).TrimStart('~');
            List<string> keys = new List<string>();
            foreach (DictionaryEntry entry in HttpRuntime.Cache)
            {
                string key = entry.Key as string;
                if (key != null && key.IndexOf(relative, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    keys.Add(key);
                }
            }

            foreach (string key in keys)
            {
                HttpRuntime.Cache.Remove(key);
            }
        }

        /// <summary>
        /// <c>BundleTable.Bundles.ResolvedFiles(name)</c>, called as during a request (#124). Call after the first
        /// request, once the bundles are registered.
        /// </summary>
        public string[] ResolvedFiles(string name)
        {
            HttpContext previous = HttpContext.Current;
            HttpContext.Current = new HttpContext(new SimpleWorkerRequest(string.Empty, string.Empty, TextWriter.Null));
            try
            {
                return BundleTable.Bundles.ResolvedFiles(name).ToArray();
            }
            finally
            {
                HttpContext.Current = previous;
            }
        }

        /// <summary>
        /// <see cref="ResolvedFiles"/>, or what resolving them threw (<c>"Type: message"</c>), so a probe of a bundle that
        /// System.Web cannot build reports instead of failing the call across the AppDomain (#149).
        /// </summary>
        public string[] ResolvedFilesOrError(string name)
        {
            try
            {
                return ResolvedFiles(name);
            }
            catch (Exception ex)
            {
                return new[] { ex.GetType().Name + ": " + ex.Message };
            }
        }

        /// <summary>What registering a probe bundle threw, or null (#149).</summary>
        public string ProbeThrown(string path) => ProbeBundles.Thrown.TryGetValue(path, out string thrown) ? thrown : null;

        /// <summary>Asks ASP.NET to shut this application down (its AppDomain unloads once idle).</summary>
        public void Shutdown() => HostingEnvironment.InitiateShutdown();

        /// <summary>How many times the bundle's transform pipeline ran since <see cref="StartCountingBuilds"/>.</summary>
        public int BuildCount(string bundleVirtualPath) => CountingTransform.Get(bundleVirtualPath);

        sealed class CountingTransform : IBundleTransform
        {
            static readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            public void Process(BundleContext context, BundleResponse response)
            {
                lock (_counts)
                {
                    _counts.TryGetValue(context.BundleVirtualPath, out int n);
                    _counts[context.BundleVirtualPath] = n + 1;
                }
            }

            public static void Reset(string path)
            {
                lock (_counts)
                {
                    _counts[path] = 0;
                }
            }

            public static int Get(string path)
            {
                lock (_counts)
                {
                    return _counts.TryGetValue(path, out int n) ? n : 0;
                }
            }
        }

        sealed class CapturingWorkerRequest : SimpleWorkerRequest, IDisposable
        {
            readonly MemoryStream _body = new MemoryStream();
            readonly Dictionary<string, string> _headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int _status = 200;

            readonly string _page;

            public CapturingWorkerRequest(string page, string query)
                : base(page, query, TextWriter.Null) => _page = page;

            // SimpleWorkerRequest treats everything after the first '/' of the page as PathInfo, so "Content/styles"
            // would arrive as FilePath "/Content" + PathInfo "/styles". IIS sends an extensionless URL whole, with no
            // PathInfo, and that matters: System.Web.Optimization ignores a request whose FilePath is a real directory
            // (here, Content/). Report paths the way IIS does. See docs/testing.md.
            string FullPath => HttpRuntime.AppDomainAppVirtualPath.TrimEnd('/') + "/" + _page;

            public override string GetUriPath() => FullPath;

            public override string GetFilePath() => FullPath;

            public override string GetPathInfo() => string.Empty;

            public override string GetFilePathTranslated() =>
                Path.Combine(HttpRuntime.AppDomainAppPath, _page.Replace('/', Path.DirectorySeparatorChar));

            public ManualResetEventSlim Done { get; } = new ManualResetEventSlim();

            public override void SendStatus(int statusCode, string statusDescription) => _status = statusCode;

            public override void SendKnownResponseHeader(int index, string value) =>
                _headers[GetKnownResponseHeaderName(index)] = value;

            public override void SendUnknownResponseHeader(string name, string value) => _headers[name] = value;

            public override void SendResponseFromMemory(byte[] data, int length) => _body.Write(data, 0, length);

            public override void SendResponseFromMemory(IntPtr data, int length)
            {
                byte[] buffer = new byte[length];
                Marshal.Copy(data, buffer, 0, length);
                _body.Write(buffer, 0, length);
            }

            // Static files are sent with TransmitFile, which arrives here rather than as memory.
            public override void SendResponseFromFile(string filename, long offset, long length)
            {
                using (FileStream file = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    CopyRange(file, offset, length);
                }
            }

            public override void SendResponseFromFile(IntPtr handle, long offset, long length)
            {
                using (FileStream file = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(handle, ownsHandle: false), FileAccess.Read))
                {
                    CopyRange(file, offset, length);
                }
            }

            void CopyRange(FileStream file, long offset, long length)
            {
                file.Seek(offset, SeekOrigin.Begin);
                long remaining = length < 0 ? file.Length - offset : length;
                byte[] buffer = new byte[81920];
                while (remaining > 0)
                {
                    int read = file.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read == 0)
                    {
                        break;
                    }

                    _body.Write(buffer, 0, read);
                    remaining -= read;
                }
            }

            public override void EndOfRequest()
            {
                base.EndOfRequest();
                Done.Set();
            }

            public void Dispose()
            {
                _body.Dispose();
                Done.Dispose();
            }

            public HostResponse ToResponse() => new HostResponse
            {
                Status = _status,
                Headers = new Dictionary<string, string>(_headers, StringComparer.OrdinalIgnoreCase),
                Body = _body.ToArray(),
            };
        }
    }

    /// <summary>A response captured by <see cref="InProcessHost"/>. Serializable so it crosses AppDomains.</summary>
    [Serializable]
    public sealed class HostResponse
    {
        public int Status { get; set; }

        public Dictionary<string, string> Headers { get; set; }

        public byte[] Body { get; set; }

        public string Text => System.Text.Encoding.UTF8.GetString(Body);
    }
}
