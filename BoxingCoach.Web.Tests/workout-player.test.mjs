import { test } from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { webcrypto } from "node:crypto";

test("player catches up after throttling, preserves pauses, restores and retries after reconnect", async () => {
    const source = await readFile(new URL("../BoxingCoach.Web/Components/Pages/WorkoutPlayer.razor.js", import.meta.url), "utf8");
    const player = await import(`data:text/javascript;base64,${Buffer.from(source).toString("base64")}`);
    const originalNow = Date.now, originalInterval = globalThis.setInterval, originalClear = globalThis.clearInterval;
    let now = 100000, tick, attempts = 0, connected = false;
    const storage = new Map(), elements = new Map();
    const ids = ["player-start", "player-pause", "player-skip", "rest-seconds", "player-sound", "player-vibration",
        "player-message", "player-stage", "player-round", "player-time", "player-cue", "player-next"];
    for (const id of ids) {
        elements.set(id, { textContent: "", value: id === "rest-seconds" ? "5" : "", checked: false,
            addEventListener(type, fn) { this[type] = fn; }, removeEventListener() {} });
    }
    globalThis.document = {
        getElementById: () => ({ querySelector: selector => elements.get(selector.slice(1)) }),
        addEventListener() {}, removeEventListener() {}
    };
    globalThis.window = { addEventListener() {}, removeEventListener() {} };
    Object.defineProperty(globalThis, "navigator", { value: {}, configurable: true });
    Object.defineProperty(globalThis, "crypto", { value: webcrypto, configurable: true });
    globalThis.sessionStorage = { getItem: key => storage.get(key), setItem: (key, value) => storage.set(key, value) };
    Date.now = () => now;
    globalThis.setInterval = fn => { tick = fn; return 1; };
    globalThis.clearInterval = () => {};
    const calls = [];
    const dotnet = { invokeMethodAsync: async (...args) => {
        attempts++;
        if (!connected) throw new Error("disconnected");
        calls.push(args);
    } };
    const exercises = [{ name: "Jab", coachingCue: "Guard up", rounds: 2, secondsPerRound: 10 }];
    try {
        player.initialize("user", 1, exercises, dotnet);
        elements.get("player-start").click();
        now += 3000;
        elements.get("player-pause").click();
        now += 20000;
        tick();
        assert.equal(elements.get("player-time").textContent, "0:07");
        elements.get("player-pause").click();
        now += 13000;
        tick();
        assert.equal(elements.get("player-stage").textContent, "Jab");
        assert.equal(elements.get("player-time").textContent, "0:09");
        player.dispose();
        now += 10000;
        player.initialize("user", 1, exercises, dotnet);
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(elements.get("player-stage").textContent, "Workout complete");
        assert.match(elements.get("player-message").textContent, /retrying/);
        assert.equal(attempts, 1);
        connected = true;
        now += 5000;
        tick();
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(calls.length, 1);
        assert.equal(calls[0][2], 2);
        assert.equal(calls[0][3], 25);
        assert.match(elements.get("player-message").textContent, /saved/);
        player.dispose();
        player.initialize("user", 1, exercises, dotnet);
        tick();
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(calls.length, 1);
        elements.get("player-start").click();
        now += 3000;
        elements.get("player-pause").click();
        now += 20000;
        elements.get("player-skip").click();
        assert.equal(elements.get("player-stage").textContent, "Rest");
        elements.get("player-skip").click();
        elements.get("player-skip").click();
        assert.match(elements.get("player-message").textContent, /nothing was logged/);
        assert.equal(calls.length, 1);
    } finally {
        player.dispose();
        Date.now = originalNow;
        globalThis.setInterval = originalInterval;
        globalThis.clearInterval = originalClear;
    }
});
