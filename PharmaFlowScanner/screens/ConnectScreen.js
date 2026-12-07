import React, { useState, useEffect, useRef } from 'react';
import {
  View, Text, TextInput, TouchableOpacity, ActivityIndicator,
  StyleSheet, KeyboardAvoidingView, Platform, ScrollView
} from 'react-native';
import { CameraView, useCameraPermissions } from 'expo-camera';
import WebSocketService from '../services/WebSocketService';

const TEAL = '#00BFA5';
const NAVY = '#1E2D40';

/**
 * ConnectScreen — QR pairing or manual IP. Auto-reconnects to last PC IP.
 */
export default function ConnectScreen({ onConnected }) {
  const [activeTab, setActiveTab] = useState('qr');
  const [ip, setIp] = useState('192.168.1.');
  const [port, setPort] = useState('5051');
  const [connecting, setConnecting] = useState(false);
  const [error, setError] = useState('');
  const [permission, requestPermission] = useCameraPermissions();
  const [scanningQR, setScanningQR] = useState(false);
  const connectingRef = useRef(false);

  useEffect(() => {
    let cancelled = false;

    (async () => {
      const last = await WebSocketService.getLastConnectedIp();
      if (cancelled) return;
      if (last?.ip) {
        setIp(last.ip);
        setPort(String(last.port || 5051));
        connectingRef.current = true;
        setConnecting(true);
        setError(`Reconnecting to ${last.ip}…`);
        await WebSocketService.autoReconnect();
      }
    })();

    const unsub = WebSocketService.onConnectionChange(({ connected, exhausted, error: err }) => {
      if (cancelled) return;
      if (connected) {
        connectingRef.current = false;
        setConnecting(false);
        setError('');
        onConnected?.();
        return;
      }

      if (exhausted) {
        connectingRef.current = false;
        setConnecting(false);
        setError(err || 'Could not connect. Check Wi‑Fi, PC IP, and that PharmaFlow is open.');
        return;
      }

      if (connectingRef.current && err) {
        setError(err);
      }
    });

    return () => {
      cancelled = true;
      unsub();
    };
  }, [onConnected]);

  const connectManual = async () => {
    const targetIp = ip.trim();
    if (!targetIp) {
      setError('Please enter an IP address');
      return;
    }
    connectingRef.current = true;
    setConnecting(true);
    setError(`Connecting to ${targetIp}…`);
    await WebSocketService.connect(targetIp, parseInt(port, 10) || 5051);
  };

  const handleQRScan = async ({ data }) => {
    if (!data || !data.startsWith('pharmaflow://')) return;
    setScanningQR(false);
    const withoutScheme = data.replace('pharmaflow://', '');
    const [scannedIp, scannedPort] = withoutScheme.split(':');
    if (!scannedIp) {
      setError('Invalid pairing QR code');
      return;
    }
    setIp(scannedIp);
    setPort(scannedPort || '5051');
    connectingRef.current = true;
    setConnecting(true);
    setError(`Connecting to ${scannedIp}…`);
    await WebSocketService.connect(scannedIp, parseInt(scannedPort, 10) || 5051);
  };

  const cancelConnect = () => {
    WebSocketService.disconnect();
    connectingRef.current = false;
    setConnecting(false);
    setError('');
  };

  return (
    <KeyboardAvoidingView style={styles.container} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
        <View style={styles.header}>
          <Text style={styles.emoji}>💊</Text>
          <Text style={styles.title}>PharmaFlow</Text>
          <Text style={styles.subtitle}>Scanner</Text>
        </View>

        <View style={styles.tabBar}>
          <TouchableOpacity
            style={[styles.tab, activeTab === 'qr' && styles.tabActive]}
            onPress={() => setActiveTab('qr')}>
            <Text style={[styles.tabText, activeTab === 'qr' && styles.tabTextActive]}>
              Scan QR
            </Text>
          </TouchableOpacity>
          <TouchableOpacity
            style={[styles.tab, activeTab === 'manual' && styles.tabActive]}
            onPress={() => setActiveTab('manual')}>
            <Text style={[styles.tabText, activeTab === 'manual' && styles.tabTextActive]}>
              Enter IP
            </Text>
          </TouchableOpacity>
        </View>

        {activeTab === 'qr' && (
          <View style={styles.card}>
            {scanningQR ? (
              <View style={styles.qrScanner}>
                <CameraView
                  style={StyleSheet.absoluteFillObject}
                  onBarcodeScanned={handleQRScan}
                  barcodeScannerSettings={{ barcodeTypes: ['qr'] }}
                />
                <TouchableOpacity style={styles.cancelBtn} onPress={() => setScanningQR(false)}>
                  <Text style={styles.cancelText}>✕  Cancel</Text>
                </TouchableOpacity>
              </View>
            ) : (
              <View style={styles.qrPrompt}>
                <Text style={styles.instructionText}>
                  On the PC: PharmaFlow → Settings → scan the pairing QR. Phone and PC must be on the same Wi‑Fi.
                </Text>
                <TouchableOpacity
                  style={styles.primaryBtn}
                  onPress={async () => {
                    if (!permission?.granted) await requestPermission();
                    setScanningQR(true);
                  }}>
                  <Text style={styles.primaryBtnText}>Open Camera</Text>
                </TouchableOpacity>
              </View>
            )}
          </View>
        )}

        {activeTab === 'manual' && (
          <View style={styles.card}>
            <Text style={styles.fieldLabel}>PC IP ADDRESS</Text>
            <TextInput
              style={styles.input}
              value={ip}
              onChangeText={setIp}
              keyboardType="numeric"
              autoCapitalize="none"
              autoCorrect={false}
              placeholder="192.168.1.100"
              placeholderTextColor="#778899"/>
            <Text style={[styles.fieldLabel, { marginTop: 12 }]}>PORT</Text>
            <TextInput
              style={styles.input}
              value={port}
              onChangeText={setPort}
              keyboardType="numeric"
              placeholder="5051"
              placeholderTextColor="#778899"/>
            <TouchableOpacity style={[styles.primaryBtn, { marginTop: 16 }]} onPress={connectManual}>
              <Text style={styles.primaryBtnText}>Connect →</Text>
            </TouchableOpacity>
          </View>
        )}

        {connecting && (
          <View style={styles.statusRow}>
            <ActivityIndicator color={TEAL} size="small" style={{ marginRight: 8 }}/>
            <Text style={styles.statusText}>{error || 'Connecting…'}</Text>
            <TouchableOpacity onPress={cancelConnect} style={{ marginLeft: 12 }}>
              <Text style={styles.cancelLink}>Cancel</Text>
            </TouchableOpacity>
          </View>
        )}
        {!connecting && error !== '' && (
          <View style={styles.errorBox}>
            <Text style={styles.errorText}>{error}</Text>
            <TouchableOpacity style={styles.retryBtn} onPress={connectManual}>
              <Text style={styles.retryText}>Retry</Text>
            </TouchableOpacity>
          </View>
        )}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: NAVY },
  scroll: { flexGrow: 1, padding: 24 },
  header: { alignItems: 'center', marginBottom: 32, marginTop: 40 },
  emoji: { fontSize: 56 },
  title: { color: 'white', fontSize: 32, fontWeight: '800', letterSpacing: 1 },
  subtitle: { color: TEAL, fontSize: 18, fontWeight: '600', marginTop: 2 },
  tabBar: { flexDirection: 'row', backgroundColor: '#152030', borderRadius: 10, marginBottom: 20, padding: 4 },
  tab: { flex: 1, paddingVertical: 10, borderRadius: 8, alignItems: 'center' },
  tabActive: { backgroundColor: TEAL },
  tabText: { color: '#88AAC8', fontSize: 13, fontWeight: '600' },
  tabTextActive: { color: 'white' },
  card: { backgroundColor: '#243446', borderRadius: 14, padding: 20, marginBottom: 16 },
  qrScanner: { height: 280, borderRadius: 10, overflow: 'hidden', position: 'relative' },
  qrPrompt: { alignItems: 'center', paddingVertical: 16 },
  instructionText: { color: '#88AAC8', textAlign: 'center', marginBottom: 20, lineHeight: 22 },
  fieldLabel: { color: '#88AAC8', fontSize: 11, fontWeight: '700', letterSpacing: 1, marginBottom: 6 },
  input: {
    backgroundColor: '#1A2A3A', color: 'white', borderRadius: 8,
    padding: 12, fontSize: 15, borderWidth: 1.5, borderColor: '#2A3E55'
  },
  primaryBtn: { backgroundColor: TEAL, borderRadius: 10, padding: 14, alignItems: 'center' },
  primaryBtnText: { color: 'white', fontWeight: '700', fontSize: 15 },
  cancelBtn: { position: 'absolute', bottom: 12, alignSelf: 'center',
    backgroundColor: '#E53935', paddingHorizontal: 20, paddingVertical: 10, borderRadius: 8 },
  cancelText: { color: 'white', fontWeight: '700' },
  statusRow: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', marginTop: 8 },
  statusText: { color: '#88AAC8', fontSize: 13, flexShrink: 1 },
  cancelLink: { color: TEAL, fontWeight: '700', fontSize: 13 },
  errorBox: { backgroundColor: '#2D1A1A', borderRadius: 10, padding: 14,
    borderLeftWidth: 4, borderLeftColor: '#E53935', marginTop: 8 },
  errorText: { color: '#FF8A80', fontSize: 13, marginBottom: 10 },
  retryBtn: { alignSelf: 'flex-start', backgroundColor: TEAL, paddingHorizontal: 16,
    paddingVertical: 8, borderRadius: 6 },
  retryText: { color: 'white', fontWeight: '700', fontSize: 13 },
});
