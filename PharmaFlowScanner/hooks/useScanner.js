import { useRef, useState, useCallback } from 'react';
import * as Haptics from 'expo-haptics';
import WebSocketService from '../services/WebSocketService';

const COOLDOWN_MS = 1500; // 1.5 second cooldown between scans

const VARIABLE_AIS = ['01', '10', '11', '17', '21', '240'];
function parseDate(value) {
  if (!/^\d{6}$/.test(value)) return null;
  const year = Number(value.slice(0, 2)) + (Number(value.slice(0, 2)) < 50 ? 2000 : 1900);
  const month = Number(value.slice(2, 4));
  const day = Number(value.slice(4, 6));
  if (month < 1 || month > 12 || day < 1 || day > new Date(year, month, 0).getDate()) return null;
  return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
}

export function parseGS1String(raw) {
  const result = { raw, gtin: '', batchNumber: '', manufactureDate: null, expiryDate: null, serialNumber: '', descriptor: '', productName: '', strength: '', dosageForm: '', unitsPerStrip: null, mrp: null, isValid: false };
  let data = String(raw || '')
    .replace(/\\u001d/gi, String.fromCharCode(29))
    .replace(/\\x1d/gi, String.fromCharCode(29));
  if (/^\](?:C[01]|d2|Q3|e0)/.test(data)) data = data.slice(3);
  let position = 0;

  const isAiAt = (index) => VARIABLE_AIS.some(ai => data.startsWith(ai, index));
  while (position < data.length) {
    if (data.charCodeAt(position) === 29) { position += 1; continue; }
    let ai = ['240', '01', '10', '11', '17', '21'].find(candidate => data.startsWith(candidate, position));
    if (!ai) {
      result.error = `Unsupported or malformed GS1 application identifier at position ${position}.`;
      break;
    }
    position += ai.length;
    let value;
    if (ai === '01' || ai === '11' || ai === '17') {
      value = data.slice(position, position + (ai === '01' ? 14 : 6));
      if (value.length !== (ai === '01' ? 14 : 6)) {
        result.error = `AI ${ai} is truncated.`;
        break;
      }
      position += value.length;
    } else {
      const delimiter = data.indexOf(String.fromCharCode(29), position);
      let boundary = delimiter;
      if (boundary < 0) {
        for (let index = position + 1; index < data.length; index += 1) {
          if (isAiAt(index)) { boundary = index; break; }
        }
      }
      if (boundary < 0) boundary = data.length;
      value = data.slice(position, boundary);
      position = boundary;
    }
    if (ai === '01') result.gtin = value;
    if (ai === '10') result.batchNumber = value;
    if (ai === '11') result.manufactureDate = parseDate(value);
    if (ai === '17') result.expiryDate = parseDate(value);
    if (ai === '21') result.serialNumber = value;
    if (ai === '240') result.descriptor = value;
  }

  if (!result.descriptor && position < data.length && data[position] !== String.fromCharCode(29)) {
    result.error = result.error || 'Unexpected data after the GS1 elements.';
  }
  const match = result.descriptor.match(/^(.*?)(\d+(?:\.\d+)?(?:mg|ml|mcg|iu|g))(tabs?|caps?|syp|inj|cream|gel|drops|bottle)(\d+)s\s*Rs\.(\d+(?:\.\d+)?)$/i);
  if (match) {
    result.productName = match[1];
    result.strength = match[2];
    result.dosageForm = match[3];
    result.unitsPerStrip = Number(match[4]);
    result.mrp = Number(match[5]);
  }
  result.isValid = position === data.length && Boolean(result.gtin || result.descriptor) && !result.error;
  return result;
}

export function validateScan(raw) {
  const parsed = parseGS1String(raw);
  const hasIdentity = Boolean(parsed.gtin || parsed.productName || parsed.descriptor);
  if (!raw || !String(raw).trim()) return { valid: false, parsed, error: 'The scan was empty.' };
  if (!parsed.isValid || !hasIdentity) return { valid: false, parsed, error: parsed.error || 'The barcode is not a supported GS1-128 barcode.' };
  if (parsed.gtin && !/^\d{14}$/.test(parsed.gtin)) {
    return { valid: false, parsed, error: 'The GS1-128 barcode contains an invalid GTIN.' };
  }
  if (parsed.gtin && !hasValidGtinCheckDigit(parsed.gtin)) {
    return { valid: false, parsed, error: 'The GS1-128 barcode contains an invalid GTIN check digit.' };
  }
  if (parsed.expiryDate === null && /(?:^|\x1d)17\d{0,6}/.test(raw)) {
    return { valid: false, parsed, error: 'The GS1-128 barcode contains an invalid expiry date.' };
  }
  return { valid: true, parsed, error: null };
}

function hasValidGtinCheckDigit(value) {
  let sum = 0;
  for (let index = value.length - 2, weight = 3; index >= 0; index -= 1, weight = weight === 3 ? 1 : 3) {
    sum += Number(value[index]) * weight;
  }
  return (10 - (sum % 10)) % 10 === Number(value[value.length - 1]);
}

/**
 * useScanner hook — manages barcode detection logic.
 * Sends the GS1 string to the desktop via WebSocket and triggers haptics.
 * Enforces a cooldown to prevent duplicate sends.
 */
export function useScanner({ onScanSent }) {
  const [lastScan, setLastScan] = useState(null);
  const [scanCount, setScanCount] = useState(0);
  const [isProcessing, setIsProcessing] = useState(false);
  const lastScanTime = useRef(0);

  const handleBarCodeScanned = useCallback(({ type, data }) => {
    const now = Date.now();

    // Cooldown guard
    if (now - lastScanTime.current < COOLDOWN_MS) return;
    if (isProcessing) return;

    lastScanTime.current = now;
    setIsProcessing(true);

    if (!data || !String(data).trim()) {
      const parsed = parseGS1String(data);
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
      onScanSent?.(data, parsed, 'The scan was empty.');
      setIsProcessing(false);
      return;
    }

    const parsed = parseGS1String(data);
    // Send raw data for desktop persistence, while exposing parsed fields immediately.
    WebSocketService.sendScan(data);

    // Haptic feedback
    Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium);

    setLastScan({ data, type, timestamp: new Date() });
    setScanCount(prev => prev + 1);
    onScanSent?.(data, parsed, null);

    // Re-enable scanning after cooldown
    setTimeout(() => setIsProcessing(false), COOLDOWN_MS);
  }, [isProcessing, onScanSent]);

  const reset = useCallback(() => {
    setScanCount(0);
    setLastScan(null);
  }, []);

  return { handleBarCodeScanned, lastScan, scanCount, isProcessing, reset };
}
