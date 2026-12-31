const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const {test} = require('node:test');
const vm = require('node:vm');
const {patchWinCoreMouseInput} = require('../../eng/scripts/patch-wincore-mouse-input.cjs');

function fixture(t, version = '3.3.2') {
    const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'maui wincore input '));
    t.after(() => fs.rmSync(directory, {recursive: true}));
    fs.writeFileSync(path.join(directory, 'package.json'), JSON.stringify({version}));
    const filename = path.join(directory, 'build', 'lib', 'winapi', 'user32.js');
    fs.mkdirSync(path.dirname(filename), {recursive: true});
    fs.writeFileSync(filename, [
        '// Preserve surrounding driver code.',
        'function setCursorAbsolute(x, y) {',
        '    const ix = Math.trunc(x);',
        '    const iy = Math.trunc(y);',
        '    SetCursorPos(ix, iy);',
        '    const verify = {x: 0, y: 0};',
        '    GetCursorPos(verify);',
        '}',
        'function unrelated() { return "unchanged"; }',
    ].join('\n'));
    return {directory, filename};
}

function runMovement(source, {x = 0, y = 0, left = 0, top = 0, width = 1920, height = 1080, sent = 1} = {}) {
    const events = [];
    const metrics = {SM_XVIRTUALSCREEN: left, SM_YVIRTUALSCREEN: top, SM_CXVIRTUALSCREEN: width, SM_CYVIRTUALSCREEN: height};
    const flags = {MOUSEEVENTF_MOVE: 1, MOUSEEVENTF_ABSOLUTE: 0x8000, MOUSEEVENTF_VIRTUALDESK: 0x4000};
    const errors = {UnknownError: Error};
    const context = {
        systemmetric_1: {SystemMetric: metrics},
        types_1: {MouseEventFlags: flags},
        driver_1: {errors},
        INPUT: {},
        koffi_1: {sizeof: () => 40},
        GetSystemMetrics: value => value,
        makeEmptyMouseEvent: () => ({type: 0, u: {mi: {dx: 0, dy: 0, dwFlags: 0}}}),
        SendInput: (count, input, size) => {
            assert.equal(count, 1);
            assert.equal(size, 40);
            events.push(...input);
            return sent;
        },
        SetCursorPos: () => assert.fail('Cursor-only movement must not be used.'),
    };
    vm.runInNewContext(`${source}\nsetCursorAbsolute(${x}, ${y});`, context);
    return events;
}

for (const newline of ['\n', '\r\n']) {
    test(`preserves surrounding code and ${JSON.stringify(newline)} separators and is idempotent`, t => {
        const {directory, filename} = fixture(t);
        fs.writeFileSync(filename, fs.readFileSync(filename, 'utf8').replaceAll('\n', newline));
        patchWinCoreMouseInput(directory, '3.3.2');
        const patched = fs.readFileSync(filename, 'utf8');
        assert.ok(patched.startsWith('// Preserve surrounding driver code.' + newline));
        assert.ok(patched.endsWith('function unrelated() { return "unchanged"; }'));
        assert.ok(!patched.replaceAll(newline, '').includes('\n'));
        patchWinCoreMouseInput(directory, '3.3.2');
        assert.equal(fs.readFileSync(filename, 'utf8'), patched);
        const [event] = runMovement(patched);
        assert.equal(event.type, 0);
        assert.equal(event.u.mi.dwFlags, 0xc001);
    });
}

for (const point of [
    {x: 0, y: 0, expectedX: 0, expectedY: 0},
    {x: 1919, y: 1079, expectedX: 65535, expectedY: 65535},
    {x: 383, y: 385, expectedX: Math.round(383 * 65535 / 1919), expectedY: Math.round(385 * 65535 / 1079)},
    {x: -1920, y: -1080, left: -1920, top: -1080, width: 3840, height: 2160, expectedX: 0, expectedY: 0},
    {x: 1919, y: 1079, left: -1920, top: -1080, width: 3840, height: 2160, expectedX: 65535, expectedY: 65535},
    {x: -960, y: -540, left: -1920, top: -1080, width: 3840, height: 2160, expectedX: Math.round(960 * 65535 / 3839), expectedY: Math.round(540 * 65535 / 2159)},
]) {
    test(`normalizes physical desktop point ${JSON.stringify(point)}`, t => {
        const {directory, filename} = fixture(t);
        patchWinCoreMouseInput(directory, '3.3.2');
        const [event] = runMovement(fs.readFileSync(filename, 'utf8'), point);
        assert.equal(event.u.mi.dx, point.expectedX);
        assert.equal(event.u.mi.dy, point.expectedY);
        assert.equal(event.u.mi.dwFlags, 0xc001);
    });
}

test('rejects a version mismatch or unsupported version without changing the driver', t => {
    for (const [installed, expected] of [['6.2.2', '3.3.2'], ['6.2.2', '6.2.2']]) {
        const {directory, filename} = fixture(t, installed);
        const original = fs.readFileSync(filename, 'utf8');
        assert.throws(() => patchWinCoreMouseInput(directory, expected), /provisioning pin|Revalidate/);
        assert.equal(fs.readFileSync(filename, 'utf8'), original);
    }
});

test('rejects unexpected or missing movement implementations without overwriting them', t => {
    const {directory, filename} = fixture(t);
    for (const source of ['function setCursorAbsolute(x, y) {\n    someNewImplementation();\n}', '// missing implementation']) {
        fs.writeFileSync(filename, source);
        assert.throws(() => patchWinCoreMouseInput(directory, '3.3.2'), /verified upstream|exactly one/);
        assert.equal(fs.readFileSync(filename, 'utf8'), source);
    }
});

test('reports injection failure and invalid desktop metrics explicitly', t => {
    const {directory, filename} = fixture(t);
    patchWinCoreMouseInput(directory, '3.3.2');
    const patched = fs.readFileSync(filename, 'utf8');
    for (const sent of [0, 0xffffffff]) {
        assert.throws(() => runMovement(patched, {sent}), /SendInput failed/);
    }
    assert.throws(() => runMovement(patched, {width: 0}), /invalid virtual desktop bounds/);
    assert.throws(() => runMovement(patched, {height: 1}), /invalid virtual desktop bounds/);
});

test('rejects a modified workaround instead of treating its marker as success', t => {
    const {directory, filename} = fixture(t);
    patchWinCoreMouseInput(directory, '3.3.2');
    const changed = fs.readFileSync(filename, 'utf8').replace('MOUSEEVENTF_VIRTUALDESK', 'MOUSEEVENTF_LEFTDOWN');
    fs.writeFileSync(filename, changed);
    assert.throws(() => patchWinCoreMouseInput(directory, '3.3.2'), /verified upstream/);
    assert.equal(fs.readFileSync(filename, 'utf8'), changed);
});
