import React, { useState, useEffect, useRef } from 'react';
import {
  View, Text, StyleSheet, TouchableOpacity, Animated, Vibration
} from 'react-native';
import { CameraView, useCameraPermissions } from 'expo-camera';
import * as Haptics from 'expo-haptics';
import WebSocketService from '../services/WebSocketService';
import { parseGS1String, useScanner } from '../hooks/useScanner';

const TEAL = '#00BFA5';
const NAVY = '#1E2D40';

/**
 * ScannerScreen — full-screen camera with continuous barcode scanning.
 * - Green border overlay when ready, yellow when processing
 * - Bottom sheet shows last scan result and session count
 * - All GS1 parsing is done on the desktop — this is just a transport layer
 */
export default function ScannerScreen({ connectedIp, onDisconnect, onScanCountChange }) {
  const [permission, requestPermission] = useCameraPermissions();
  const [lastAck, setLastAck] = useState('');
  const [flashAnim] = useState(new Animated.Value(0));
  const [isConnected, setIsConnected] = useState(true);
  const [lastParsed, setLastParsed] = useState(null);

  const { handleBarCodeScanned, lastScan, scanCount, isProcessing } = useScanner({
      onScanSent: (data, parsed, error) => {
        if (error) {
          setLastAck(`INVALID: ${error}`);
          return;
        }
        setLastParsed(parsed || parseGS1String(data));
      Animated.sequence([
        Animated.timing(flashAnim, { toValue: 1, duration: 100, useNativeDriver: true }),
        Animated.timing(flashAnim, { toValue: 0, duration: 400, useNativeDriver: true }),
      ]).start();
    }
  });

  useEffect(() => {
    onScanCountChange?.(scanCount);
  }, [scanCount, onScanCountChange]);

  // Listen for ACK from desktop (product name confirmation)
  useEffect(() => {
    const unsub = WebSocketService.onMessage((msg) => {
       if (msg.startsWith('ERROR:INVALID_SCAN:')) {
         setLastAck(msg.replace('ERROR:INVALID_SCAN:', ''));
       } else if (msg.startsWith('ACK:')) {
        setLastAck(msg.replace('ACK:', ''));
      }
    });

    const unsubConn = WebSocketService.onConnectionChange(({ connected }) => {
      setIsConnected(connected);
      if (!connected) onDisconnect?.();
    });

    return () => { unsub(); unsubConn(); };
  }, []);

  useEffect(() => {
    if (!permission?.granted) requestPermission();
  }, []);

  if (!permission?.granted) {
    return (
      <View style={styles.center}>
        <Text style={styles.permText}>Camera permission is required.</Text>
        <TouchableOpacity style={styles.btn} onPress={requestPermission}>
          <Text style={styles.btnText}>Grant Permission</Text>
        </TouchableOpacity>
      </View>
    );
  }

  const borderColor = isProcessing ? '#FDD835' : TEAL;

  return (
    <View style={styles.container}>
      {/* Camera viewfinder */}
      <CameraView
        style={styles.camera}
        facing="back"
        onBarcodeScanned={handleBarCodeScanned}
        barcodeScannerSettings={{
          barcodeTypes: ['qr', 'code128', 'ean13', 'datamatrix', 'pdf417'],
        }}>

        {/* Green flash overlay on successful scan */}
        <Animated.View style={[
          StyleSheet.absoluteFillObject,
          { backgroundColor: TEAL, opacity: flashAnim }
        ]} pointerEvents="none" />

        {/* Viewfinder border */}
        <View style={[styles.viewfinderBorder, { borderColor }]}>
          {/* Corner decorations */}
          <View style={[styles.corner, styles.cornerTL, { borderColor }]} />
          <View style={[styles.corner, styles.cornerTR, { borderColor }]} />
          <View style={[styles.corner, styles.cornerBL, { borderColor }]} />
          <View style={[styles.corner, styles.cornerBR, { borderColor }]} />
        </View>

        {/* Top status bar */}
        <View style={styles.topBar}>
          <View style={styles.connDot} />
          <Text style={styles.topBarText}>
            {isConnected ? `Connected to ${connectedIp}` : 'Disconnected'}
          </Text>
        </View>

        {/* Scan ready hint */}
        <View style={styles.hintContainer}>
          <Text style={styles.hintText}>
            {isProcessing ? '⏳ Processing...' : 'Point camera at barcode'}
          </Text>
        </View>
      </CameraView>

      {/* Bottom sheet */}
      <View style={styles.bottomSheet}>
        <View style={styles.bottomRow}>
          <View>
            <Text style={styles.lastScanLabel}>LAST SCAN</Text>
            <Text style={styles.lastScanValue} numberOfLines={1}>
              {lastScan?.data
                ? (lastAck || lastScan.data.substring(0, 40))
                : 'No scans yet'}
            </Text>
            {lastScan && (
              <Text style={styles.lastScanTime}>
                {lastScan.timestamp.toLocaleTimeString()}
              </Text>
            )}
          </View>
          <View style={styles.countBadge}>
            <Text style={styles.countNum}>{scanCount}</Text>
            <Text style={styles.countLabel}>scans</Text>
          </View>
        </View>
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: '#000' },
  camera: { flex: 1 },
  center: { flex: 1, justifyContent: 'center', alignItems: 'center', backgroundColor: NAVY },
  permText: { color: 'white', fontSize: 16, marginBottom: 20 },
  btn: { backgroundColor: TEAL, padding: 14, borderRadius: 10 },
  btnText: { color: 'white', fontWeight: '700', fontSize: 15 },

  viewfinderBorder: {
    position: 'absolute', top: '20%', left: '10%', right: '10%', bottom: '28%',
    borderWidth: 2, borderRadius: 12,
  },
  corner: { position: 'absolute', width: 24, height: 24, borderWidth: 3 },
  cornerTL: { top: -1, left: -1, borderRightWidth: 0, borderBottomWidth: 0, borderTopLeftRadius: 8 },
  cornerTR: { top: -1, right: -1, borderLeftWidth: 0, borderBottomWidth: 0, borderTopRightRadius: 8 },
  cornerBL: { bottom: -1, left: -1, borderRightWidth: 0, borderTopWidth: 0, borderBottomLeftRadius: 8 },
  cornerBR: { bottom: -1, right: -1, borderLeftWidth: 0, borderTopWidth: 0, borderBottomRightRadius: 8 },

  topBar: {
    flexDirection: 'row', alignItems: 'center',
    backgroundColor: 'rgba(30,45,64,0.85)',
    paddingHorizontal: 16, paddingVertical: 10,
    margin: 12, borderRadius: 20,
    alignSelf: 'center',
  },
  connDot: { width: 8, height: 8, borderRadius: 4, backgroundColor: TEAL, marginRight: 8 },
  topBarText: { color: 'white', fontSize: 13, fontWeight: '600' },

  hintContainer: {
    position: 'absolute', bottom: '32%', left: 0, right: 0, alignItems: 'center',
  },
  hintText: {
    color: 'rgba(255,255,255,0.7)', fontSize: 14,
    backgroundColor: 'rgba(0,0,0,0.4)', paddingHorizontal: 16,
    paddingVertical: 6, borderRadius: 20,
  },

  bottomSheet: {
    backgroundColor: NAVY, paddingHorizontal: 20, paddingVertical: 16,
    minHeight: 110,
  },
  bottomRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  lastScanLabel: { color: '#88AAC8', fontSize: 10, fontWeight: '700', letterSpacing: 1, marginBottom: 4 },
  lastScanValue: { color: 'white', fontSize: 15, fontWeight: '600', maxWidth: 260 },
  lastScanTime: { color: '#88AAC8', fontSize: 11, marginTop: 2 },
  countBadge: {
    backgroundColor: '#243446', width: 64, height: 64, borderRadius: 32,
    justifyContent: 'center', alignItems: 'center',
    borderWidth: 2, borderColor: TEAL,
  },
  countNum: { color: TEAL, fontSize: 22, fontWeight: '800' },
  countLabel: { color: '#88AAC8', fontSize: 10 },
});
