import { useCallback, useEffect, useRef, useState } from 'react';

interface SpeechRecognitionAlternativeLike {
  readonly transcript: string;
}

interface SpeechRecognitionResultLike {
  readonly isFinal: boolean;
  readonly length: number;
  [index: number]: SpeechRecognitionAlternativeLike | undefined;
}

interface SpeechRecognitionEventLike {
  readonly resultIndex: number;
  readonly results: {
    readonly length: number;
    [index: number]: SpeechRecognitionResultLike | undefined;
  };
}

interface SpeechRecognitionErrorEventLike {
  readonly error: string;
}

interface SpeechRecognitionLike {
  lang: string;
  continuous: boolean;
  interimResults: boolean;
  onstart: (() => void) | null;
  onend: (() => void) | null;
  onresult: ((event: SpeechRecognitionEventLike) => void) | null;
  onerror: ((event: SpeechRecognitionErrorEventLike) => void) | null;
  start(): void;
  stop(): void;
  abort(): void;
}

type SpeechRecognitionConstructor = new () => SpeechRecognitionLike;

interface SpeechWindow extends Window {
  SpeechRecognition?: SpeechRecognitionConstructor;
  webkitSpeechRecognition?: SpeechRecognitionConstructor;
}

export interface VoiceCaptureState {
  isSupported: boolean;
  unavailableReason: string | null;
  isListening: boolean;
  interimTranscript: string;
  error: string | null;
  start: () => void;
  stop: () => void;
  toggle: () => void;
}

function getSpeechConstructor(): SpeechRecognitionConstructor | null {
  if (typeof window === 'undefined') {
    return null;
  }
  const speechWindow = window as SpeechWindow;
  return speechWindow.SpeechRecognition ?? speechWindow.webkitSpeechRecognition ?? null;
}

function isLocalhostContext(): boolean {
  if (typeof window === 'undefined') {
    return true;
  }
  const host = window.location.hostname;
  return host === 'localhost' || host === '127.0.0.1' || host === '::1';
}

function resolveAvailability(): { isSupported: boolean; unavailableReason: string | null } {
  const ctor = getSpeechConstructor();
  if (!ctor) {
    return {
      isSupported: false,
      unavailableReason: 'Ta przeglądarka nie obsługuje dyktowania głosowego.',
    };
  }
  if (typeof window !== 'undefined' && window.isSecureContext === false && !isLocalhostContext()) {
    return {
      isSupported: false,
      unavailableReason: 'Dyktowanie głosowe wymaga bezpiecznego połączenia HTTPS.',
    };
  }
  return { isSupported: true, unavailableReason: null };
}

export function useVoiceCapture(
  onFinalTranscript: (text: string) => void,
  lang = 'pl-PL',
): VoiceCaptureState {
  const availability = resolveAvailability();
  const [isListening, setIsListening] = useState(false);
  const [interimTranscript, setInterimTranscript] = useState('');
  const [error, setError] = useState<string | null>(null);

  const recognitionRef = useRef<SpeechRecognitionLike | null>(null);
  const callbackRef = useRef(onFinalTranscript);
  callbackRef.current = onFinalTranscript;

  const stop = useCallback(() => {
    const recognition = recognitionRef.current;
    if (recognition) {
      recognition.stop();
    }
    setIsListening(false);
    setInterimTranscript('');
  }, []);

  const start = useCallback(() => {
    const current = resolveAvailability();
    if (!current.isSupported) {
      setError(current.unavailableReason);
      return;
    }

    const Ctor = getSpeechConstructor();
    if (!Ctor) {
      return;
    }

    setError(null);
    const recognition = new Ctor();
    recognition.lang = lang;
    recognition.continuous = true;
    recognition.interimResults = true;

    recognition.onstart = () => setIsListening(true);
    recognition.onend = () => {
      setIsListening(false);
      setInterimTranscript('');
    };
    recognition.onerror = (event) => {
      if (event.error === 'not-allowed' || event.error === 'service-not-allowed') {
        setError('Brak dostępu do mikrofonu.');
      } else if (event.error !== 'no-speech' && event.error !== 'aborted') {
        setError('Dyktowanie zostało przerwane. Możesz pisać bezpośrednio.');
      }
      setIsListening(false);
      setInterimTranscript('');
    };
    recognition.onresult = (event) => {
      let finalChunk = '';
      let interimChunk = '';
      for (let i = event.resultIndex; i < event.results.length; i += 1) {
        const result = event.results[i];
        const transcript = result?.[0]?.transcript ?? '';
        if (result?.isFinal) {
          finalChunk += transcript;
        } else {
          interimChunk += transcript;
        }
      }
      setInterimTranscript(interimChunk.trim());
      if (finalChunk.trim().length > 0) {
        callbackRef.current(finalChunk.trim());
      }
    };

    recognitionRef.current = recognition;
    try {
      recognition.start();
    } catch {
      setError('Nie udało się uruchomić mikrofonu.');
      setIsListening(false);
    }
  }, [lang]);

  const toggle = useCallback(() => {
    if (isListening) {
      stop();
    } else {
      start();
    }
  }, [isListening, start, stop]);

  useEffect(() => {
    return () => {
      recognitionRef.current?.abort();
      recognitionRef.current = null;
    };
  }, []);

  return {
    isSupported: availability.isSupported,
    unavailableReason: availability.unavailableReason,
    isListening,
    interimTranscript,
    error,
    start,
    stop,
    toggle,
  };
}
