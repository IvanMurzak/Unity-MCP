/** The part of undici's `Dispatcher` that `fetch` calls; `RequestInit` does not declare the option. */
interface FetchDispatcher {
  dispatch(options: object, handler: object): boolean;
}

/**
 * The dispatcher of a `fetch` whose request names none. The first key works with the built-in `fetch` of every Node
 * version; the second may hold one that Node 22 and 24 cannot use (an app that loaded undici 8).
 */
function globalDispatcher(): FetchDispatcher {
  const slots = globalThis as unknown as Record<symbol, FetchDispatcher | undefined>;
  return (slots[Symbol.for('undici.globalDispatcher.1')] ?? slots[Symbol.for('undici.globalDispatcher.2')])!;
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
