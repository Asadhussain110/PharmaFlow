import React, { useState, useEffect } from 'react';
import {
  View, Text, TouchableOpacity, StyleSheet, SafeAreaView
} from 'react-native';
import ConnectScreen from './screens/ConnectScreen';
import ScannerScreen from './screens/ScannerScreen';
import StatusScreen from './screens/StatusScreen';
import WebSocketService from './services/WebSocketService';

const TEAL = '#00BFA5';
const NAVY = '#1E2D40';

export default function App() {
  const [screen, setScreen] = useState('connect'); // 'connect' | 'scanner' | 'status'
  const [connectedIp, setConnectedIp] = useState(null);
  const [connectedAt, setConnectedAt] = useState(null);
  const [sessionScans, setSessionScans] = useState(0);

  useEffect(() => {
    const unsub = WebSocketService.onConnectionChange(({ connected, ip }) => {
      if (connected) {
        setConnectedIp(ip);
        setConnectedAt(Date.now());
        setScreen('scanner');
      } else {
        // Don't auto-jump to connect if we were already on scanner — let user decide
      }
    });
    return () => unsub();
  }, []);

  const handleConnected = () => {
    setConnectedAt(Date.now());
    setScreen('scanner');
  };

  const handleDisconnect = () => {
    setConnectedIp(null);
    setConnectedAt(null);
    setSessionScans(0);
    setScreen('connect');
  };

  const isConnected = screen !== 'connect';

  return (
    <SafeAreaView style={styles.root}>
      {/* Screens */}
      {screen === 'connect' && (
        <ConnectScreen onConnected={handleConnected}/>
      )}
      {screen === 'scanner' && (
        <ScannerScreen
          connectedIp={connectedIp}
          onDisconnect={handleDisconnect}
          onScanCountChange={(count) => setSessionScans(count)}/>
      )}
      {screen === 'status' && (
        <StatusScreen
          connectedIp={connectedIp}
          scanCount={sessionScans}
          connectedAt={connectedAt}
          onDisconnect={handleDisconnect}/>
      )}

      {/* Bottom tab bar (visible when connected) */}
      {isConnected && (
        <View style={styles.tabBar}>
          <TouchableOpacity
            style={[styles.tab, screen === 'scanner' && styles.tabActive]}
            onPress={() => setScreen('scanner')}>
            <Text style={styles.tabIcon}>📷</Text>
            <Text style={[styles.tabLabel, screen === 'scanner' && styles.tabLabelActive]}>Scan</Text>
          </TouchableOpacity>
          <TouchableOpacity
            style={[styles.tab, screen === 'status' && styles.tabActive]}
            onPress={() => setScreen('status')}>
            <Text style={styles.tabIcon}>📶</Text>
            <Text style={[styles.tabLabel, screen === 'status' && styles.tabLabelActive]}>Status</Text>
          </TouchableOpacity>
        </View>
      )}
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: NAVY },
  tabBar: {
    flexDirection: 'row', backgroundColor: '#152030',
    borderTopWidth: 1, borderTopColor: '#243446',
    paddingBottom: 8,
  },
  tab: { flex: 1, alignItems: 'center', paddingTop: 10, paddingBottom: 4 },
  tabActive: { borderTopWidth: 2, borderTopColor: TEAL },
  tabIcon: { fontSize: 20 },
  tabLabel: { color: '#88AAC8', fontSize: 11, marginTop: 3 },
  tabLabelActive: { color: TEAL, fontWeight: '700' },
});
