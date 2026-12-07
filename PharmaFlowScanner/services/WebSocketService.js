import AsyncStorage from '@react-native-async-storage/async-storage';

const LAST_IP_KEY = '@pharmaflow_last_ip';
const LAST_PORT_KEY = '@pharmaflow_last_port';
const CONNECT_TIMEOUT_MS = 8000;
const PING_INTERVAL_MS = 15000;
const RECONNECT_DELAY_MS = 3000;

/**
 * WebSocketService — connection to the PharmaFlow desktop app.
 *
 * Protocol:
 *   Phone → Desktop:  "SCAN:[gs1_string]" | "PING"
 *   Desktop → Phone:  "ACK:[product_name]" | "PONG" | "ERROR:[reason]"
 */
class WebSocketService {
  constructor() {
    this.ws = null;
    this.ip = null;
    this.port = 5051;
    this.messageHandlers = [];
    this.connectionHandlers = [];
    this.pingInterval = null;
    this.connectTimer = null;
    this.reconnectTimer = null;
    this.missedPongs = 0;
    this.reconnectAttempts = 0;
    this.maxReconnectAttempts = 5;
    this.isConnecting = false;
    this.manualDisconnect = false;
    this.lastError = null;
  }

  async connect(ip, port = 5051) {
    this.ip = (ip || '').trim();
    this.port = Number(port) || 5051;
    this.manualDisconnect = false;
    this.reconnectAttempts = 0;
    this.lastError = null;
    this._clearReconnectTimer();
    // Always allow a fresh manual/auto connect attempt
    this.isConnecting = false;
    await this._openConnection();
  }

  disconnect() {
    this.manualDisconnect = true;
    this._clearReconnectTimer();
    this._clearConnectTimer();
    this._stopPing();
    this._closeSocket(false);
    this.isConnecting = false;
    this._notifyConnectionChange(false, null);
  }

  sendScan(gs1String) {
    // WebSocket text frames are Unicode strings. Do not URI/JSON encode or
    // replace GS (ASCII 0x1D): it is the FNC1 delimiter in GS1-128.
    this._send(`SCAN:${String(gs1String ?? '')}`);
  }

  onMessage(callback) {
    this.messageHandlers.push(callback);
    return () => {
      this.messageHandlers = this.messageHandlers.filter(h => h !== callback);
    };
  }

  onConnectionChange(callback) {
    this.connectionHandlers.push(callback);
    return () => {
      this.connectionHandlers = this.connectionHandlers.filter(h => h !== callback);
    };
  }

  async getLastConnectedIp() {
    try {
      const ip = await AsyncStorage.getItem(LAST_IP_KEY);
      const port = await AsyncStorage.getItem(LAST_PORT_KEY);
      return ip ? { ip, port: port ? parseInt(port, 10) : 5051 } : null;
    } catch {
      return null;
    }
  }

  async autoReconnect() {
    const last = await this.getLastConnectedIp();
    if (!last) return false;
    await this.connect(last.ip, last.port);
    return true;
  }

  async _openConnection() {
    if (!this.ip) {
      this.lastError = 'Missing PC IP address';
      this._notifyConnectionChange(false, null, true);
      return;
    }

    if (this.isConnecting) return;
    this.isConnecting = true;
    this._closeSocket(false);

    const url = `ws://${this.ip}:${this.port}`;

    try {
      const ws = new WebSocket(url);
      this.ws = ws;

      this._clearConnectTimer();
      this.connectTimer = setTimeout(() => {
        if (this.ws === ws && ws.readyState !== WebSocket.OPEN) {
          this.lastError = `Timed out connecting to ${this.ip}:${this.port}`;
          try { ws.close(); } catch {}
          this.isConnecting = false;
          this._notifyConnectionChange(false, null);
          if (!this.manualDisconnect) this._scheduleReconnect();
        }
      }, CONNECT_TIMEOUT_MS);

      ws.onopen = async () => {
        if (this.ws !== ws) return;
        this._clearConnectTimer();
        this.isConnecting = false;
        this.reconnectAttempts = 0;
        this.missedPongs = 0;
        this.lastError = null;

        try {
          await AsyncStorage.setItem(LAST_IP_KEY, this.ip);
          await AsyncStorage.setItem(LAST_PORT_KEY, String(this.port));
        } catch {}

        this._notifyConnectionChange(true, this.ip);
        this._startPing();
      };

      ws.onmessage = (event) => {
        if (this.ws !== ws) return;
        const msg = event.data;
        if (msg === 'PONG') {
          this.missedPongs = 0;
          return;
        }
        this.messageHandlers.forEach(h => h(msg));
      };

      ws.onerror = () => {
        if (this.ws !== ws) return;
        this.lastError = `Cannot reach ${this.ip}:${this.port}. Same Wi‑Fi? PharmaFlow running?`;
      };

      ws.onclose = () => {
        if (this.ws !== ws) return;
        this._clearConnectTimer();
        this._stopPing();
        this.ws = null;
        this.isConnecting = false;
        this._notifyConnectionChange(false, null);
        if (!this.manualDisconnect) this._scheduleReconnect();
      };
    } catch (err) {
      this.isConnecting = false;
      this.lastError = err?.message || 'Connection failed';
      this._notifyConnectionChange(false, null);
      if (!this.manualDisconnect) this._scheduleReconnect();
    }
  }

  _closeSocket(notify) {
    const ws = this.ws;
    this.ws = null;
    if (!ws) return;
    try {
      ws.onopen = null;
      ws.onmessage = null;
      ws.onerror = null;
      ws.onclose = null;
      ws.close();
    } catch {}
    if (notify) this._notifyConnectionChange(false, null);
  }

  _send(message) {
    if (this.ws && this.ws.readyState === WebSocket.OPEN) {
      this.ws.send(message);
    }
  }

  _startPing() {
    this._stopPing();
    this.pingInterval = setInterval(() => {
      if (!this.ws || this.ws.readyState !== WebSocket.OPEN) return;
      this._send('PING');
      this.missedPongs += 1;
      if (this.missedPongs >= 3) {
        this.lastError = 'Connection lost (no response from PC)';
        this._stopPing();
        this._closeSocket(true);
        if (!this.manualDisconnect) this._scheduleReconnect();
      }
    }, PING_INTERVAL_MS);
  }

  _stopPing() {
    if (this.pingInterval) {
      clearInterval(this.pingInterval);
      this.pingInterval = null;
    }
  }

  _clearConnectTimer() {
    if (this.connectTimer) {
      clearTimeout(this.connectTimer);
      this.connectTimer = null;
    }
  }

  _clearReconnectTimer() {
    if (this.reconnectTimer) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
  }

  _scheduleReconnect() {
    if (this.manualDisconnect) return;
    this._clearReconnectTimer();

    if (this.reconnectAttempts >= this.maxReconnectAttempts) {
      this._notifyConnectionChange(false, null, true);
      return;
    }

    this.reconnectAttempts += 1;
    this.reconnectTimer = setTimeout(() => {
      if (!this.manualDisconnect) this._openConnection();
    }, RECONNECT_DELAY_MS);
  }

  _notifyConnectionChange(connected, ip, exhausted = false) {
    const payload = {
      connected,
      ip,
      exhausted,
      error: connected ? null : this.lastError,
    };
    this.connectionHandlers.forEach(h => h(payload));
  }
}

export default new WebSocketService();
