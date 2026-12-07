import React, { useState, useEffect } from 'react';
import { View, Text, StyleSheet, TouchableOpacity } from 'react-native';
import WebSocketService from '../services/WebSocketService';

const TEAL = '#00BFA5';
const NAVY = '#1E2D40';

/**
 * StatusScreen — connection stats and disconnect/reconnect controls.
 */
export default function StatusScreen({ connectedIp, scanCount, connectedAt, onDisconnect }) {
  const [duration, setDuration] = useState('0 minutes');

  useEffect(() => {
    if (!connectedAt) return;
    const interval = setInterval(() => {
      const mins = Math.floor((Date.now() - connectedAt) / 60000);
      setDuration(mins < 1 ? 'Just connected' : `${mins} minute${mins !== 1 ? 's' : ''}`);
    }, 30000);

    // Set immediately
    const mins = Math.floor((Date.now() - connectedAt) / 60000);
    setDuration(mins < 1 ? 'Just connected' : `${mins} minute${mins !== 1 ? 's' : ''}`);

    return () => clearInterval(interval);
  }, [connectedAt]);

  const handleDisconnect = () => {
    WebSocketService.disconnect();
    onDisconnect?.();
  };

  return (
    <View style={styles.container}>
      <View style={styles.header}>
        <Text style={styles.emoji}>📱</Text>
        <Text style={styles.title}>Scanner Status</Text>
      </View>

      <View style={styles.card}>
        <Row label="Connected PC" value={connectedIp || '—'} accent/>
        <Row label="Connection Duration" value={duration}/>
        <Row label="Scans This Session" value={String(scanCount ?? 0)} accent/>
        <Row label="WebSocket Port" value="5051"/>
      </View>

      <TouchableOpacity style={styles.disconnectBtn} onPress={handleDisconnect}>
        <Text style={styles.disconnectText}>⏏  Disconnect</Text>
      </TouchableOpacity>

      <Text style={styles.hint}>
        To reconnect, scan the QR code in PharmaFlow Settings again,
        or go back and enter the IP manually.
      </Text>
    </View>
  );
}

function Row({ label, value, accent }) {
  return (
    <View style={styles.row}>
      <Text style={styles.rowLabel}>{label}</Text>
      <Text style={[styles.rowValue, accent && { color: TEAL }]}>{value}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: NAVY, padding: 24 },
  header: { alignItems: 'center', marginVertical: 32 },
  emoji: { fontSize: 48 },
  title: { color: 'white', fontSize: 24, fontWeight: '700', marginTop: 8 },
  card: {
    backgroundColor: '#243446', borderRadius: 14, overflow: 'hidden', marginBottom: 24,
  },
  row: {
    flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center',
    paddingHorizontal: 18, paddingVertical: 14,
    borderBottomWidth: 1, borderBottomColor: '#1A2A3A',
  },
  rowLabel: { color: '#88AAC8', fontSize: 13 },
  rowValue: { color: 'white', fontSize: 14, fontWeight: '600' },
  disconnectBtn: {
    backgroundColor: '#E53935', borderRadius: 12, padding: 15, alignItems: 'center', marginBottom: 20,
  },
  disconnectText: { color: 'white', fontWeight: '700', fontSize: 16 },
  hint: { color: '#445566', textAlign: 'center', fontSize: 12, lineHeight: 18 },
});
