"""Check the packaged notices and offline Help resource wiring, not legal compliance."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
source = root / 'Source'
help_ui = (source/'HelpWindow.cs').read_text()
build = (source/'Build.cmd').read_text()
test_ui = (root/'Tests/TestUi.cmd').read_text()
native_test = (root/'Tests/TestUi.cs').read_text()
about = (source/'AboutWindow.cs').read_text()

notices = [
    ('License and notices', 'LICENSE_NOTICE.txt', 'SBAB.LicenseNotice.txt'),
    ('Third-party notices', 'THIRD_PARTY_NOTICES.txt', 'SBAB.ThirdPartyNotices.txt'),
    ('Privacy policy', 'PRIVACY.txt', 'SBAB.Privacy.txt'),
    ('Warranty and safe use', 'DISCLAIMER.txt', 'SBAB.Disclaimer.txt'),
    ('GNU GPL v2 text', 'GPL-2.0-COPYING.txt', 'SBAB.GPL2.txt'),
]
for title, filename, resource in notices:
    assert (root/filename).is_file() and (root/filename).stat().st_size > 100
    assert f'AddResourceTopic("{title}", "{resource}");' in help_ui
    arg = '/resource:..\\' + filename + ',' + resource
    assert arg in build and arg in test_ui
    assert title in native_test and title in about
assert 'GetManifestResourceStream(resource)' in help_ui
assert 'topics.Items.Count != 19' in native_test
assert (root/'GPL-2.0-COPYING.txt').read_bytes() == (root/'Effects_Addon/COPYING').read_bytes() == (root/'Limiter_Addon/COPYING').read_bytes()
for p in ['Effects_Addon/Source/aeffectx.h','Effects_Addon/Legacy_Source/aeffectx.h','Limiter_Addon/Source/aeffectx.h']:
    assert 'Copyright (c) 2006 Javier Serrano Polo' in (root/p).read_text()
for p in ['PhonePeakLimiter.cs','PhoneSpaceProcessor.cs']:
    assert 'SPDX-License-Identifier: GPL-2.0-or-later' in (source/p).read_text()
privacy = (root/'PRIVACY.txt').read_text()
for phrase in ['developer analytics','process identifiers','%LOCALAPPDATA%','phone-autostart.txt',
               'peer IP addresses','unencrypted HTTP','three preferences','diagnostics report',
               'Stop server','Disconnect selected','Start saved server with SBAB','support contact']:
    assert phrase in privacy, phrase
disclaimer = (root/'DISCLAIMER.txt').read_text()
for phrase in ['as is','applicable law','Wi-Fi','uninterrupted or skip-free audio','sample-perfect',
               'hearing-safety guarantees','mission-critical','cannot lawfully be excluded',
               'does not add restrictions']:
    assert phrase in disclaimer, phrase
license_notice = (root/'LICENSE_NOTICE.txt').read_text()
assert 'GPL-2.0-or-later' in license_notice and 'DISCLAIMER.txt' in license_notice
assert (root/'LICENSE').read_bytes() == (root/'GPL-2.0-COPYING.txt').read_bytes()
assert 'APPLICATION LICENSE — GPL-2.0-or-later' in license_notice
assert 'any later version' in license_notice
assert 'SB Audio Buff is licensed under GPL-2.0-or-later' in about
assert 'pending publisher approval' not in about.lower()
assert 'https://sb-ssd-temps.proboards.com/' in privacy
assert 'https://sb-ssd-temps.proboards.com/' in license_notice
assert "https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy" in privacy and "https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy" in about and "https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy" in license_notice
print('PASS: five canonical offline legal resources, versioned privacy/warranty notices, original GPL text and attribution, explicit application-license status.')
