// KitapCell Kör (E2EE) P2P CGNAT Relay — Cloudflare Workers + Durable Objects (Ücretsiz Katman)
// Bu sunucu yalnızca topicHash odasındaki AES-256-GCM şifreli WebSocket çerçevelerini eşler arasında iletir.
// Hiçbir kitap, yorum, kapak veya anahtar saklamaz ve şifre çözemez.

export default {
  async fetch(request, env) {
    const url = new URL(request.url)
    const match = url.pathname.match(/^\/p2p\/v1\/relay\/([a-f0-9]{16,128})$/i)
    if (!match) return new Response('KitapCell P2P Blind Relay OK', { status: 200 })

    const topicHash = match[1].toLowerCase()
    const id = env.RELAY_ROOMS.idFromName(topicHash)
    const stub = env.RELAY_ROOMS.get(id)
    return stub.fetch(request)
  },
}

export class RelayRoom {
  constructor(state) {
    this.state = state
    this.peers = new Map()
  }

  async fetch(request) {
    if (request.headers.get('Upgrade') !== 'websocket')
      return new Response('WebSocket required', { status: 426 })

    const url = new URL(request.url)
    const nodeId = url.searchParams.get('nodeId') || crypto.randomUUID()
    const pair = new WebSocketPair()
    const [client, server] = Object.values(pair)

    server.accept()
    this.peers.set(nodeId, server)

    server.addEventListener('message', (event) => {
      if (typeof event.data !== 'string' || event.data.length > 4 * 1024 * 1024) return
      let frame
      try { frame = JSON.parse(event.data) } catch { return }
      if (frame?.toNodeId) {
        const target = this.peers.get(frame.toNodeId)
        if (target && target.readyState === 1) target.send(event.data)
      } else {
        for (const [id, ws] of this.peers.entries()) {
          if (id !== nodeId && ws.readyState === 1) ws.send(event.data)
        }
      }
    })

    const cleanup = () => { this.peers.delete(nodeId) }
    server.addEventListener('close', cleanup)
    server.addEventListener('error', cleanup)

    return new Response(null, { status: 101, webSocket: client })
  }
}
