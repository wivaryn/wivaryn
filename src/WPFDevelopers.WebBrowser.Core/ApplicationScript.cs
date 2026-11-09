namespace WPFDevelopers.WebBrowser;

internal static class ApplicationScript
{
    internal const string Source = """
        (() => {
          if (window !== window.top) return;
          const documentId = crypto.randomUUID();
          const pending = new Map();
          let sequence = 0;
          const send = request => window.chrome.webview.postMessage("wd-app-v1:" + JSON.stringify(request));
          const settle = (key, error, value) => {
            const item = pending.get(key);
            if (!item) return;
            pending.delete(key);
            clearTimeout(item.timer);
            item.signal?.removeEventListener("abort", item.abort);
            if (error) item.reject(error); else item.resolve(value);
          };
          window.chrome.webview.addEventListener("message", event => {
            const reply = event.data;
            if (!reply || reply.Version !== 1 || reply.Document !== documentId) return;
            settle(reply.Key, reply.Error !== null ? new Error(reply.Error) : null, reply.Value);
          });
          Object.defineProperty(window, "wdHost", { value: Object.freeze({
            request(command, argument, options = {}) {
              const signal = options.signal;
              if (signal?.aborted) return Promise.reject(new DOMException("Aborted", "AbortError"));
              if (pending.size >= 32) return Promise.reject(new Error("busy"));
              const key = String(++sequence);
              const request = { Version: 1, Document: documentId, Key: key, Command: command,
                Argument: argument === undefined ? null : argument, Cancel: false };
              return new Promise((resolve, reject) => {
                const timer = setTimeout(() => {
                  try { send({ ...request, Argument: null, Cancel: true }); }
                  catch (error) { settle(key, error); return; }
                  settle(key, new Error("timed_out"));
                }, 30000);
                const abort = () => {
                  try { send({ ...request, Argument: null, Cancel: true }); }
                  catch (error) { settle(key, error); return; }
                  settle(key, new DOMException("Aborted", "AbortError"));
                };
                pending.set(key, { resolve, reject, timer, signal, abort });
                signal?.addEventListener("abort", abort, { once: true });
                try { send(request); }
                catch (error) { settle(key, error); }
              });
            }
          }), configurable: false, writable: false });
        })();
        """;
}
