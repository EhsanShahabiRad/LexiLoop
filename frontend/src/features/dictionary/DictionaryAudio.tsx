import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";

export function useDictionaryAudio(scope: string) {
  const player = useRef<HTMLAudioElement | null>(null);
  const [playing, setPlaying] = useState<string | null>(null);
  const [failed, setFailed] = useState<string | null>(null);
  useEffect(() => {
    player.current?.pause(); player.current = null; setPlaying(null); setFailed(null);
    return () => { player.current?.pause(); player.current = null; };
  }, [scope]);
  async function play(id: string, url: string) {
    if (playing === id) { player.current?.pause(); setPlaying(null); return; }
    player.current?.pause();
    const audio = new Audio(); audio.preload = "none"; player.current = audio;
    setFailed(null); setPlaying(id);
    audio.onended = () => { if (player.current === audio) setPlaying(null); };
    audio.onerror = () => { if (player.current === audio) { setPlaying(null); setFailed(id); } };
    audio.src = url;
    try { await audio.play(); } catch { if (player.current === audio) { setPlaying(null); setFailed(id); } }
  }
  return { playing, failed, play };
}
export type DictionaryAudioState = ReturnType<typeof useDictionaryAudio>;
export function DictionaryAudioButton({ url, id, label, audio }: {
  url?: string | null; id: string; label: string; audio: DictionaryAudioState;
}) {
  const { t } = useTranslation();
  let playable = false;
  try { playable = !!url && ["https:", "http:"].includes(new URL(url, window.location.href).protocol); } catch { /* Invalid stored URL remains unavailable. */ }
  return <div className="dictionary-audio">
    <button type="button" className="dictionary-audio-button secondary-button" disabled={!playable}
      aria-label={t(audio.playing === id ? "dictionary.presentation.stopAudio" : "dictionary.presentation.playAudio", { text: label })}
      aria-pressed={audio.playing === id} title={!playable ? t("dictionary.presentation.noAudio") : undefined}
      onClick={() => { if (url && playable) void audio.play(id, url); }}>
      <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M4 9h4l5-4v14l-5-4H4zM16 8c3 2 3 6 0 8M19 5c5 4 5 10 0 14" fill="none" stroke="currentColor" strokeWidth="1.7" /></svg>
    </button>
    {audio.failed === id && <span role="alert">{t("dictionary.presentation.audioFailed")}</span>}
  </div>;
}
