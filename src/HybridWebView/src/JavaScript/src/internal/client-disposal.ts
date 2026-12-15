import type { NativeClient } from '../core.js'

const callbacks = new WeakMap<NativeClient, Set<() => void>>()

export function onClientDisposed(client: NativeClient, callback: () => void): () => void {
  let registered = callbacks.get(client)
  if (!registered) { registered = new Set(); callbacks.set(client, registered) }
  registered.add(callback)
  return () => { registered.delete(callback) }
}

export function disposeClientBindings(client: NativeClient): void {
  const registered = callbacks.get(client)
  callbacks.delete(client)
  for (const callback of registered ?? []) callback()
}
