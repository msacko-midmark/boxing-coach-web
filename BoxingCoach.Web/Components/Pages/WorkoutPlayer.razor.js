let cleanup;

export function initialize(userId, planId, exercises, dotnet) {
    cleanup?.();
    const root = document.getElementById("workout-player");
    const el = id => root.querySelector(`#${id}`);
    const key = `cornerwork-player:${userId}:${planId}`;
    const start = el("player-start"), pause = el("player-pause"), skip = el("player-skip");
    const restInput = el("rest-seconds"), sound = el("player-sound"), vibration = el("player-vibration");
    const message = el("player-message");
    let state = null, saving = false, disposed = false, audio = null, retryAt = 0;
    try {
        const stored = sessionStorage.getItem(key);
        if (stored) state = JSON.parse(stored);
    } catch {
        message.textContent = "This browser cannot restore workout progress. Keep this page open.";
    }

    function persist() {
        try { sessionStorage.setItem(key, JSON.stringify(state)); }
        catch { message.textContent = "Progress cannot be saved on this device. Keep this page open."; }
    }
    function notify() {
        if (vibration.checked && typeof navigator.vibrate === "function") navigator.vibrate(150);
        if (sound.checked && audio && audio.state === "running") {
            const oscillator = audio.createOscillator(), gain = audio.createGain();
            oscillator.connect(gain); gain.connect(audio.destination);
            oscillator.frequency.value = 660; gain.gain.value = 0.12;
            oscillator.start(); oscillator.stop(audio.currentTime + 0.15);
        }
    }
    function makeStages(rest) {
        const rounds = exercises.flatMap(exercise => Array.from({ length: exercise.rounds }, (_, i) =>
            ({ kind: "work", name: exercise.name, cue: exercise.coachingCue, round: i + 1, total: exercise.rounds, seconds: exercise.secondsPerRound })));
        return rounds.flatMap((round, i) => i < rounds.length - 1 && rest > 0
            ? [round, { kind: "rest", name: "Rest", cue: "Breathe and recover.", seconds: rest }]
            : [round]);
    }
    function advance(now, skipped = false) {
        const stage = state.stages[state.index];
        const remaining = Math.max(0, state.deadline - now);
        state.elapsedMs += Math.max(0, stage.seconds * 1000 - remaining);
        if (!skipped && stage.kind === "work") state.completedRounds++;
        state.index++;
        if (state.index === state.stages.length) {
            state.finished = true;
            state.deadline = 0;
        } else {
            state.deadline = (skipped ? now : state.deadline) + state.stages[state.index].seconds * 1000;
        }
    }
    function update() {
        if (!state) return;
        const now = Date.now();
        if (!state.paused && !state.finished) {
            let changed = false;
            while (!state.finished && now >= state.deadline) {
                advance(state.deadline);
                changed = true;
            }
            if (changed) { persist(); notify(); }
        }
        start.hidden = !state.finished;
        start.textContent = "Start another workout";
        pause.hidden = state.finished;
        skip.hidden = state.finished;
        restInput.disabled = !state.finished;
        pause.textContent = state.paused ? "Resume" : "Pause";
        if (state.finished) {
            const totalRounds = state.stages.filter(stage => stage.kind === "work").length;
            el("player-stage").textContent = state.completedRounds === totalRounds ? "Workout complete" : "Workout ended";
            el("player-round").textContent = `${state.completedRounds} of ${totalRounds} rounds timed`;
            el("player-time").textContent = `${Math.ceil(state.elapsedMs / 60000)} minutes on the timer (rounded up; excludes pauses)`;
            el("player-cue").textContent = "";
            el("player-next").textContent = "";
            if (!state.completedRounds) message.textContent = "No full rounds were completed, so nothing was logged.";
            else if (state.saved) message.textContent = "Workout saved to your history.";
            else if (!saving && now >= retryAt) save();
            return;
        }
        const stage = state.stages[state.index];
        const remaining = state.paused ? state.remaining : Math.max(0, state.deadline - now);
        const seconds = Math.ceil(remaining / 1000);
        el("player-stage").textContent = stage.kind === "rest" ? "Rest" : stage.name;
        el("player-round").textContent = stage.kind === "work" ? `Round ${stage.round} of ${stage.total}` : "";
        el("player-time").textContent = `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
        el("player-cue").textContent = stage.cue || "";
        const next = state.stages.slice(state.index + 1).find(item => item.kind === "work");
        el("player-next").textContent = next ? `Next drill: ${next.name} (round ${next.round})` : "Next: completion";
    }
    async function save() {
        saving = true;
        message.textContent = "Saving your completed workout...";
        try {
            await dotnet.invokeMethodAsync("SaveCompletedAsync", state.id, state.completedRounds, Math.max(1, Math.ceil(state.elapsedMs / 1000)));
            if (disposed) return;
            state.saved = true;
            persist();
            if (!disposed) message.textContent = "Workout saved to your history.";
        } catch {
            retryAt = Date.now() + 5000;
            if (!disposed) message.textContent = "Could not save yet. Keep this page open or reopen it after reconnecting; retrying automatically.";
        } finally { saving = false; }
    }
    function onStart() {
        const rest = Number(restInput.value);
        if (!Number.isInteger(rest) || rest < 0 || rest > 300) {
            message.textContent = "Enter a rest time from 0 to 300 seconds.";
            return;
        }
        if (!exercises.length) { message.textContent = "This workout has no drills to play."; return; }
        if (state?.finished && state.completedRounds && !state.saved) {
            message.textContent = "The previous workout has not saved yet. Reconnect before starting another.";
            return;
        }
        if (sound.checked) enableSound();
        if (vibration.checked && typeof navigator.vibrate !== "function")
            message.textContent = "Vibration is unavailable on this device.";
        const stages = makeStages(rest);
        state = { id: crypto.randomUUID(), stages, index: 0, deadline: Date.now() + stages[0].seconds * 1000,
            elapsedMs: 0, completedRounds: 0, paused: false, finished: false, saved: false };
        persist(); update();
    }
    function enableSound() {
        if (!sound.checked) return;
        const AudioContext = window.AudioContext || window.webkitAudioContext;
        if (!AudioContext) { message.textContent = "Sound is unavailable; the timer will continue."; return; }
        audio ??= new AudioContext();
        audio.resume().catch(() => { message.textContent = "Sound is unavailable; the timer will continue."; });
    }
    function onPause() {
        update();
        if (state.finished) return;
        if (state.paused) { state.deadline = Date.now() + state.remaining; state.paused = false; }
        else { state.remaining = Math.max(0, state.deadline - Date.now()); state.paused = true; }
        persist(); update();
    }
    function onSkip() {
        update();
        if (state.finished) return;
        const now = Date.now();
        if (state.paused) state.deadline = now + state.remaining;
        advance(now, true);
        if (state.paused && !state.finished) state.remaining = state.stages[state.index].seconds * 1000;
        persist(); notify(); update();
    }
    start.addEventListener("click", onStart);
    pause.addEventListener("click", onPause);
    skip.addEventListener("click", onSkip);
    sound.addEventListener("change", enableSound);
    const timer = setInterval(update, 250);
    document.addEventListener("visibilitychange", update);
    window.addEventListener("online", update);
    cleanup = () => {
        disposed = true;
        clearInterval(timer);
        document.removeEventListener("visibilitychange", update);
        window.removeEventListener("online", update);
        start.removeEventListener("click", onStart);
        pause.removeEventListener("click", onPause);
        skip.removeEventListener("click", onSkip);
        sound.removeEventListener("change", enableSound);
        if (audio) audio.close().catch(error => console.error("Could not close the workout audio context.", error));
    };
    update();
}

export function dispose() {
    cleanup?.();
    cleanup = null;
}
