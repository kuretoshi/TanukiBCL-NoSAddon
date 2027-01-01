// Pass a desktop, Tauri or mobile checkout. Use that client's own compiler and dependencies.
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { createRequire } from 'node:module';
import { resolve } from 'node:path';

const root = resolve(process.argv[2]);
const mobile = existsSync(resolve(root, 'src/app/voice/spatialAudio.ts'));
const { build } = createRequire(resolve(root, 'package.json'))('esbuild');
const source = mobile ? "export * from './src/app/voice/spatialAudio';" : `
    export * from './src/renderer/voice/spatialAudio';
    export * from './src/common/AddonLink';
    export * from './src/main/nosAddonLink';
    export * from './src/main/tanukiAddonState';`;
const bundle = await build({
    stdin: { contents: source, resolveDir: root, loader: 'ts' },
    bundle: true, platform: 'node', format: 'esm', write: false,
});
const api = await import('data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64'));
const state = { mod: 'NoS', nosAddonIds: ['tanuki.bcl.roles'], gameState: 1, map: 0, currentCamera: 7, closedDoors: [] };
const me = { id: 4, clientId: 14, x: 0, y: 0, isDead: false, isImpostor: false };
const other = { id: 0, clientId: 10, x: 1, y: 0, isDead: false, isImpostor: false };
const input = {
    state, settings: { enableSpatialAudio: true }, activeLobbySettings: { maxDistance: 5.32 },
    me, other, maxDistance: 5.32, impostorRadioClientId: -1,
};
const listen = (changes = {}) => api.calculateVoiceAudio({ ...input, ...changes });
const normal = listen();
assert(normal.gain > 0 && !normal.radioEcho);
if (!mobile) {
    const channels = { heroes: [], portable: [], megaphones: [], dying: [], interviews: [], jamming: [],
        echoes: [], muted: [], speech: [] };
    assert(api.validAddonChannels(channels, Date.now()));
    for (const invalid of [[0, 0], [256], [-1], ['1'], [1.2], null, Array.from({ length: 25 }, (_, i) => i)])
        assert(!api.validAddonChannels({ ...channels, kites: invalid }, Date.now()));
    channels.kites = [0, 8];
    assert(api.validAddonChannels(channels, Date.now()));
    // Steam Deck resolves a Proton endpoint even without a Windows environment.
    const prior = process.env.LOCALAPPDATA;
    delete process.env.LOCALAPPDATA;
    api.nosAddonLink.current = () => ({ channels });
    const linked = await api.readTanukiAddonState(12, state);
    assert.deepEqual(linked.nosKites, [0, 8]);
    assert.equal((await api.readTanukiAddonState(12, { ...state, gameState: 2 })).nosKites, undefined);
    delete channels.kites;
    assert.deepEqual((await api.readTanukiAddonState(12, state)).nosKites, []);
    if (prior !== undefined) process.env.LOCALAPPDATA = prior;
}
state.nosKites = [0, 8];
const flying = listen();
assert.equal(flying.gain, normal.gain * .45);
assert(flying.radioEcho && flying.reverb && flying.reverbStrength === 35);
assert.equal(listen({ other: { ...other, id: 8 } }).gain, flying.gain);
assert.deepEqual(listen({ other: { ...other, id: 1 } }), normal);
assert.deepEqual(listen({ state: { ...state, nosAddonIds: [] } }), normal);
assert.equal(listen({ other: { ...other, x: 20 } }).gain, 0);
assert.equal(listen({ other: { ...other, disconnected: true } }).gain, 0);
assert.equal(listen({ other: { ...other, isDead: true } }).radioEcho, false);
assert.equal(listen({ state: { ...state, gameState: 2 } }).radioEcho, false);
state.nosKites = [];
assert.deepEqual(listen(), normal);
console.log('PASS kite voice: simultaneous speakers, attenuation, echo, proximity, meeting and release', root);
