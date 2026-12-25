const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const marker = '// MAUI workaround: inject movement so WinUI recognizes drag gestures.';

function patchWinCoreMouseInput(driverDirectory, expectedVersion) {
    const {version} = JSON.parse(fs.readFileSync(path.join(driverDirectory, 'package.json'), 'utf8'));
    assert.equal(version, expectedVersion, `Installed WinCore must match the provisioning pin (${expectedVersion}).`);

    assert.equal(version, '3.3.2', `Revalidate the WinCore mouse-input workaround for version ${version} before provisioning.`);

    const filename = path.join(driverDirectory, 'build', 'lib', 'winapi', 'user32.js');
    const source = fs.readFileSync(filename, 'utf8');
    const pattern = /^function setCursorAbsolute\(x, y\) \{\r?\n[\s\S]*?^\}/gm;
    const matches = [...source.matchAll(pattern)];
    assert.equal(matches.length, 1, 'Expected exactly one WinCore setCursorAbsolute implementation.');
    const original = matches[0][0];
    const newline = original.includes('\r\n') ? '\r\n' : '\n';
    const replacement = [
        'function setCursorAbsolute(x, y) {',
        `    ${marker}`,
        '    const left = GetSystemMetrics(systemmetric_1.SystemMetric.SM_XVIRTUALSCREEN);',
        '    const top = GetSystemMetrics(systemmetric_1.SystemMetric.SM_YVIRTUALSCREEN);',
        '    const width = GetSystemMetrics(systemmetric_1.SystemMetric.SM_CXVIRTUALSCREEN);',
        '    const height = GetSystemMetrics(systemmetric_1.SystemMetric.SM_CYVIRTUALSCREEN);',
        '    if (width <= 1 || height <= 1) {',
        "        throw new driver_1.errors.UnknownError('Cannot inject mouse movement: invalid virtual desktop bounds.');",
        '    }',
        '    const event = makeEmptyMouseEvent();',
        '    event.u.mi.dx = Math.max(0, Math.min(65535, Math.round((Math.trunc(x) - left) * 65535 / (width - 1))));',
        '    event.u.mi.dy = Math.max(0, Math.min(65535, Math.round((Math.trunc(y) - top) * 65535 / (height - 1))));',
        '    event.u.mi.dwFlags = types_1.MouseEventFlags.MOUSEEVENTF_MOVE | types_1.MouseEventFlags.MOUSEEVENTF_ABSOLUTE | types_1.MouseEventFlags.MOUSEEVENTF_VIRTUALDESK;',
        '    const sent = SendInput(1, [event], (0, koffi_1.sizeof)(INPUT));',
        '    if (sent !== 1) {',
        "        throw new driver_1.errors.UnknownError('SendInput failed to inject mouse movement (sent ' + sent + ' of 1 events).');",
        '    }',
        '}',
    ].join(newline);

    if (original === replacement) {
        console.log(`WinCore ${version}: mouse-input workaround is already applied.`);
        return;
    }

    assert.ok(!source.includes(marker) && original.includes('SetCursorPos(ix, iy)') && original.includes('GetCursorPos(verify)'),
        'WinCore mouse movement differs from the verified upstream implementation; refusing to overwrite it.');
    fs.writeFileSync(filename, source.slice(0, matches[0].index) + replacement + source.slice(matches[0].index + original.length));
    console.log(`WinCore ${version}: applied injected mouse movement for WinUI drag recognition.`);
}

module.exports = {patchWinCoreMouseInput};

if (require.main === module) {
    assert.ok(process.argv[2], 'Provide the expected WinCore version from eng/Versions.props.');
    const appiumHome = process.env.APPIUM_HOME || path.join(os.homedir(), '.appium');
    patchWinCoreMouseInput(path.join(appiumHome, 'node_modules', 'appium-wincore-driver'), process.argv[2]);
}