/** The part of undici's `Dispatcher` that `fetch` calls; `RequestInit` does not declare the option. */
interface FetchDispatcher {
  dispatch(options: object, handler: object): boolean;
}

/**
 * The dispatcher Node's `fetch` uses when the request names none. Its undici reads the second key since version 8
 * (Node 26); the other key may hold one it cannot use, set by an undici of another version that the process loaded.
 */
function globalDispatcher(): FetchDispatcher {
  const slots = globalThis as unknown as Record<symbol, FetchDispatcher | undefined>;
  const key = Number.parseInt(process.versions.undici ?? '', 10) >= 8 ? 2 : 1;
  return (slots[Symbol.for(`undici.globalDispatcher.${key}`)] ?? slots[Symbol.for('undici.globalDispatcher.1')])!;
}

/**
 * `fetch` options that leave the deadline to the caller's abort signal. Node's `fetch` gives up by itself after 300 s
 * without response headers, or without a new part of the body (`fetch failed`, `UND_ERR_HEADERS_TIMEOUT`), whatever
 * the signal allows; a build or a code run in the editor takes longer. The request still goes through the global
 * dispatcher, so its proxy settings apply. It is looked up per request: Node creates it with the first `fetch`.
 */
export const CALLER_DEADLINE_ONLY: { readonly dispatcher: FetchDispatcher } = {
  dispatcher: {
    dispatch: (options, handler) => globalDispatcher().dispatch({ ...options, headersTimeout: 0, bodyTimeout: 0 }, handler),
  },
};
