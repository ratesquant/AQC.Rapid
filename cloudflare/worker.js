const PAIRING_CODE_PATTERN = /^[A-Za-z0-9_-]{22}$/;
const MAX_MESSAGE_BYTES = 64 * 1024;
const PAIRING_TIMEOUT_MS = 15 * 60 * 1000;
const ALLOWED_SIGNAL_TYPES = new Set(["offer", "answer", "ice"]);

export default {
  async fetch(request, env) {
	const url = new URL(request.url);
	const match = url.pathname.match(/^\/pair\/([A-Za-z0-9_-]{22})$/);
	if (request.method !== "GET" || !match) {
	  return new Response("Not found", { status: 404 });
	}
	if (request.headers.get("Upgrade") !== "websocket") {
	  return new Response("WebSocket upgrade required", { status: 426 });
	}

	const role = url.searchParams.get("role");
	if (role !== "host" && role !== "join") {
	  return new Response("Invalid pairing role", { status: 400 });
	}
	if (!PAIRING_CODE_PATTERN.test(match[1])) {
	  return new Response("Invalid pairing code", { status: 400 });
	}

	const roomId = env.PAIRING_ROOMS.idFromName(match[1]);
	return env.PAIRING_ROOMS.get(roomId).fetch(request);
  }
};

export class PairingRoom {
  constructor(state) {
	this.state = state;
  }

  async fetch(request) {
	if (request.headers.get("Upgrade") !== "websocket") {
	  return new Response("WebSocket upgrade required", { status: 426 });
	}

	const role = new URL(request.url).searchParams.get("role");
	if (role !== "host" && role !== "join") {
	  return new Response("Invalid pairing role", { status: 400 });
	}

	const sockets = this.state.getWebSockets();
	const paired = await this.state.storage.get("paired");
	if (sockets.length >= 2 || paired) {
	  return new Response("This pairing code has already been used", { status: 410 });
	}
	if (sockets.some((socket) => socket.deserializeAttachment().role === role)) {
	  return new Response("That pairing role is already connected", { status: 409 });
	}
	if (sockets.length === 0 && role !== "host") {
	  return new Response("Waiting for the person who created the code", { status: 409 });
	}
	if (sockets.length === 1 && role !== "join") {
	  return new Response("This pairing code is already waiting for a peer", { status: 409 });
	}

	const pair = new WebSocketPair();
	const client = pair[0];
	const server = pair[1];
	this.state.acceptWebSocket(server);
	server.serializeAttachment({ role });
	await this.state.storage.setAlarm(Date.now() + PAIRING_TIMEOUT_MS);

	if (sockets.length === 1) {
	  await this.state.storage.put("paired", true);
	  server.send(JSON.stringify({ type: "paired" }));
	  sockets[0].send(JSON.stringify({ type: "peer-joined" }));
	}

	return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(socket, message) {
	if (typeof message !== "string" || new TextEncoder().encode(message).byteLength > MAX_MESSAGE_BYTES) {
	  socket.close(1009, "Message too large or invalid");
	  return;
	}

	let envelope;
	try {
	  envelope = JSON.parse(message);
	} catch {
	  socket.close(1007, "Invalid JSON");
	  return;
	}
	if (!envelope || !ALLOWED_SIGNAL_TYPES.has(envelope.type) || typeof envelope.payload !== "string") {
	  socket.close(1008, "Unsupported signaling message");
	  return;
	}

	const peer = this.state.getWebSockets().find((candidate) => candidate !== socket);
	if (!peer) {
	  socket.close(1008, "Peer is not connected");
	  return;
	}

	await this.state.storage.setAlarm(Date.now() + PAIRING_TIMEOUT_MS);
	peer.send(message);
  }

  webSocketClose(socket) {
	for (const peer of this.state.getWebSockets()) {
	  if (peer !== socket) {
		try {
		  peer.send(JSON.stringify({ type: "peer-left" }));
		} catch {
		  peer.close(1011, "Peer disconnected");
		}
	  }
	}
  }

  async webSocketError(socket) {
	socket.close(1011, "WebSocket error");
  }

  async alarm() {
	for (const socket of this.state.getWebSockets()) {
	  socket.close(1000, "Pairing expired");
	}
	await this.state.storage.deleteAll();
  }
}
