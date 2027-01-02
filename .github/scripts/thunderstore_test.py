"""Tests thunderstore.py without the internet: spoiled packages, and a stand-in for GitHub and Thunderstore on this computer. python thunderstore_test.py"""
import contextlib, hashlib, http.server, importlib.util, io, json, os, shutil, struct, sys, tempfile, threading, warnings, zipfile

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location('thunderstore', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'thunderstore.py'))
T = importlib.util.module_from_spec(spec); spec.loader.exec_module(T)
REPO, TAG, KEY = 'somebody/some-mod', 'v1.2.3', 'made-up-key'
ICON = b'\x89PNG\r\n\x1a\n\0\0\0\rIHDR' + struct.pack('>II', 256, 256)
MANIFEST = {'name': T.NAME, 'version_number': '1.2.3', 'website_url': 'https://github.com/' + REPO, 'description': 'd', 'dependencies': ['Modding_Council-BepInExPack_of_Legend-5.4.2100']}
PAGE = '# Mod\nIts %s.' % T.MADE_WITH_AI
count = 0


def same(wanted, got, what):
    global count
    count += 1
    assert wanted == got, '%s\n  wanted: %r\n  got:    %r' % (what, wanted, got)


def has(part, got): same(True, part in got, '"%s" is not in: %s' % (part, got))


def fails(what):
    try: what()
    except T.Wrong as e:
        same(False, KEY in str(e), 'the key is in the message'); return str(e)
    assert False, 'nobody noticed'


def pack(change=None, manifest=None, twice=False):
    files = {n: b'x' for n in T.MOD}; files.update({'README.md': PAGE.encode(), 'icon.png': ICON, 'plugins/WolHud/wifi_weak.png': b'x'})
    files['manifest.json'] = json.dumps({**MANIFEST, **(manifest or {})}).encode(); files.update(change or {})
    out = io.BytesIO()
    with zipfile.ZipFile(out, 'w') as z, warnings.catch_warnings():
        warnings.simplefilter('ignore')
        for n, d in files.items():
            if d is not None: z.writestr(n, d)
        if twice: z.writestr('README.md', b'again')
    return out.getvalue()


def wrong(data, said=None): return '; '.join(T.faults(data, TAG, REPO, hashlib.sha256(data).hexdigest() if said is None else said))


def spoiled():
    good = pack()
    same('', wrong(good), 'a good one')
    same('', wrong(good, 'SHA-256: ' + hashlib.sha256(good).hexdigest().upper()), 'written in capitals')
    has('does not name its SHA-256', wrong(good, 'nothing')); has('is no zip', wrong(b'hello'))
    for part, change in [('icon.png is missing', {'icon.png': None}), ('plugins/LiteNetLib.dll is missing', {'plugins/LiteNetLib.dll': None}), ('manifest.json is missing', {'manifest.json': None}),
                         ('plugins/WolMultiplayer.pdb does not belong', {'plugins/WolMultiplayer.pdb': b'x'}), ('plugins/Assembly-CSharp.dll does not belong', {'plugins/Assembly-CSharp.dll': b'x'}),
                         ('../x.dll does not belong', {'../x.dll': b'x'}), ('mod/manifest.json does not belong', {'mod/manifest.json': b'x'}), ('no PNG of 256x256', {'icon.png': ICON[:16] + struct.pack('>II', 255, 256)}),
                         ('no PNG of 256x256', {'icon.png': b'GIF'}), ('begins with a BOM', {'README.md': b'\xef\xbb\xbf# Mod'}), ('not UTF-8', {'README.md': b'\xff\xfe'}), ('not filled in', {'README.md': b'<VERSION>'}), ('made with AI', {'README.md': b'# Mod'}),
                         ('cannot be read', {'manifest.json': b'{'}), ('cannot be read', {'manifest.json': b'[]'})]: has(part, wrong(pack(change)))
    for part, change in [('says version 1.2.4, the release is v1.2.3', {'version_number': '1.2.4'}), ('a new package', {'name': 'Online-Multiplayer'}), ('not for this repository', {'website_url': 'https://github.com/other/one'}),
                         ('1 to 250', {'description': 'd' * 251}), ('1 to 250', {'description': ''}), ('must depend on', {'dependencies': []}), ('must depend on', {'dependencies': MANIFEST['dependencies'] + ['A-B-1.0.0']})]:
        has(part, wrong(pack(manifest=change)))
    has('a name is in it twice', wrong(pack(twice=True)))
    data = bytearray(good); data[data.index(b'# Mod')] ^= 1
    has('damaged', wrong(bytes(data)))
    asset = lambda *names: {'tag_name': TAG, 'assets': [{'name': n} for n in names]}
    same(None, T.package_of(asset('WolMultiplayer-v1.2.3.zip'), TAG), 'a release that is not for the shop')
    same(T.ASSET, T.package_of(asset('a.zip', T.ASSET), TAG)['name'], 'one that is')
    for release in asset('For-Thunderstore.zip'), asset(T.ASSET, T.ASSET), {**asset(T.ASSET), 'draft': True}, {**asset(T.ASSET), 'tag_name': 'v1.2.4'}: fails(lambda: T.package_of(release, TAG))


class Server(http.server.BaseHTTPRequestHandler):
    answers, seen = {}, []
    def log_message(self, *a): pass
    def answer(self):
        body = self.rfile.read(int(self.headers.get('Content-Length') or 0)); Server.seen.append((self.command, self.path, self.headers.get('Authorization'), body))
        status, data, headers = Server.answers.get((self.command, self.path), (404, b'{}', {}))
        self.send_response(status)
        for k, v in headers.items(): self.send_header(k, v)
        self.send_header('Content-Length', str(len(data))); self.end_headers(); self.wfile.write(data)
    do_GET = do_POST = do_PUT = answer


def whole():
    server = http.server.ThreadingHTTPServer(('127.0.0.1', 0), Server); threading.Thread(target=server.serve_forever, daemon=True).start()
    at = 'http://127.0.0.1:%d' % server.server_port; data = pack(); js = lambda o: json.dumps(o).encode()
    uuid = '01234567-89ab-cdef-0123-456789abcdef'; api = '/api/experimental/'; half = len(data) // 2
    release = {'tag_name': TAG, 'body': 'b', 'assets': [{'name': T.ASSET, 'size': len(data), 'browser_download_url': at + '/file'}]}
    urls = [{'part_number': 1, 'url': at + '/p1', 'offset': 0, 'length': half}, {'part_number': 2, 'url': at + '/p2', 'offset': half, 'length': len(data) - half}]

    def good():
        Server.seen.clear(); Server.answers.clear()
        Server.answers.update({('GET', '/repos/%s/releases/tags/%s' % (REPO, TAG)): (200, js(release), {}), ('GET', '/file'): (200, data, {}),
            ('POST', api + 'usermedia/initiate-upload/'): (201, js({'user_media': {'uuid': uuid}, 'upload_urls': urls}), {}),
            ('PUT', '/p1'): (200, b'', {'ETag': '"e1"'}), ('PUT', '/p2'): (200, b'', {'ETag': '"e2"'}), ('POST', api + 'usermedia/%s/finish-upload/' % uuid): (200, b'{}', {}),
            ('POST', api + 'usermedia/%s/abort-upload/' % uuid): (200, b'{}', {}), ('POST', api + 'submission/submit/'): (200, js({'package_version': {'version_number': '1.2.3'}}), {})})

    def send(team='team', key=KEY, categories=()): return T.upload(data, TAG, team, key, categories, at)
    good()
    same((data, 'b'), T.fetch(TAG, REPO, 'gh', at), 'the package is fetched')
    same([('GET', 'Bearer gh'), ('GET', None)], [(s[0], s[2]) for s in Server.seen], 'the token goes only to the list of the release')
    fails(lambda: T.fetch('v1.2.3; rm', REPO, '', at)); fails(lambda: T.fetch('v9.9.9', REPO, '', at))
    Server.answers[('GET', '/file')] = (200, data[:-1], {}); has('whole', fails(lambda: T.fetch(TAG, REPO, '', at)))
    good(); same(at + '/c/wizard-of-legend/p/team/Online_Multiplayer/', send(), 'the page')
    puts = [s for s in Server.seen if s[0] == 'PUT']
    same(data, b''.join(s[3] for s in puts), 'all of it arrived'); same([None, None], [s[2] for s in puts], 'the key does not go to the store of files')
    same([{'ETag': '"e1"', 'PartNumber': 1}, {'ETag': '"e2"', 'PartNumber': 2}], json.loads(Server.seen[-2][3])['parts'], 'the parts')
    sent = json.loads(Server.seen[-1][3]); same(('team', ['wizard-of-legend'], uuid, False), (sent['author_name'], sent['communities'], sent['upload_uuid'], sent['has_nsfw_content']), 'what is asked for')
    same({}, sent['community_categories'], 'no category')
    good(); send(categories=['ai-generated']); same({'wizard-of-legend': ['ai-generated']}, json.loads(Server.seen[-1][3])['community_categories'], 'the category, in the shape of their API')
    asked = api + 'community/wizard-of-legend/category/'; other = {'name': 'Mods', 'slug': 'mods'}; ours = {'name': 'AI Generated', 'slug': 'ai-generated'}
    some = lambda found, more=None: (200, js({'pagination': {'next_link': more, 'previous_link': None}, 'results': found}), {})
    for answer, slugs, part in [(some([other, ours]), ['ai-generated'], 'With the category'), (some([]), [], 'this community has none'), (some([other]), [], 'this community has none'), ((500, b'oh', {}), [], 'answer 500'), ((200, b'oh', {}), [], 'did not say'),
                                ((200, b'[]', {}), [], 'did not say'), ((200, b'{"results":[{}]}', {}), [], 'did not say'), (some([other], at + asked + '?cursor=2'), ['ai-generated'], 'With the category'), (some([other], at + '/elsewhere'), [], 'did not say'), (some([other], at + asked), [], 'did not say')]:
        good(); Server.answers[('GET', asked)] = answer; Server.answers[('GET', asked + '?cursor=2')] = some([ours])
        got, said = T.ai_category(at); same(slugs, got, 'the categories'); has(part, said); same(True, all(s[1].startswith(asked) and s[2] is None for s in Server.seen), 'without the key, and nobody else is asked')
    got, said = T.ai_category('http://127.0.0.1:1'); same([], got, 'no line'); has('did not say', said)
    for team, key, part in [('', KEY, 'THUNDERSTORE_TEAM is missing'), ('team', '', 'secret THUNDERSTORE_TOKEN'), ('a/b', KEY, 'no name of a team'), ('_a', KEY, 'no name of a team'), ('a b', KEY, 'no name of a team'), ('https://thunderstore.io/c/x/p/team/', KEY, '(35 characters) is no name of a team')]:
        good(); has(part, fails(lambda: send(team, key))); same([], Server.seen, 'nobody was asked')
    good(); Server.answers[('GET', api + 'package/team/Online_Multiplayer/1.2.3/')] = (200, b'{}', {})
    has('already', fails(send)); same(1, len(Server.seen), 'nothing was sent')
    for path, status, answer, part in [('usermedia/initiate-upload/', 401, b'{"detail":"Invalid token."}', 'does not accept the key'), ('usermedia/initiate-upload/', 302, b'', 'answer 302'),
                                       ('submission/submit/', 400, b'{"file":["Package of the same namespace, name and version already exists"]}', 'has version 1.2.3'),
                                       ('submission/submit/', 400, b'{"author_name":["Object not found"]}', 'may not upload for the team that THUNDERSTORE_TEAM names'), ('submission/submit/', 500, b'oh', 'answer 500: oh')]:
        good(); Server.answers[('POST', api + path)] = (status, answer, {'Location': at + '/elsewhere'} if status == 302 else {}); has(part, fails(send))
        same(False, any('elsewhere' in s[1] for s in Server.seen), 'the key is not sent on')
    good(); Server.answers[('PUT', '/p2')] = (500, b'', {}); has('did not arrive', fails(send)); same(True, Server.seen[-1][1].endswith('abort-upload/'), 'and taken back')
    server.shutdown()


def steps():
    """The two steps of the workflow, without any line: what they say, and what the next one reads."""
    folder = tempfile.mkdtemp(prefix='thunderstore-'); file, out, told = (os.path.join(folder, n) for n in ('package.zip', 'out', 'summary'))
    data = pack(); text = hashlib.sha256(data).hexdigest(); kept = dict(os.environ), T.fetch, T.upload, T.ai_category
    os.environ.update(GITHUB_REPOSITORY=REPO, GITHUB_OUTPUT=out, GITHUB_STEP_SUMMARY=told, THUNDERSTORE_TEAM=' team\n', THUNDERSTORE_TOKEN=KEY + '\n')

    def run(what):
        said = io.StringIO()
        with contextlib.redirect_stdout(said): code = T.main([what, TAG, file])
        same(False, KEY in said.getvalue(), 'the key is not said')
        return code, said.getvalue()
    try:
        T.fetch = lambda *a: (data, text)
        T.upload = lambda d, tag, team, key, categories: 'page of %s %s %s' % (team, key == KEY, categories)
        T.ai_category = lambda: (['a'], 'What became of the category.')
        same((0, True), (run('check')[0], os.path.isfile(file)), 'looked at'); has('found=true', open(out).read())
        code, said = run('upload'); same(0, code, 'uploaded'); has("version 1.2.3. Its page: page of team True ['a'] (if ***", said); has('What became of the category.', open(told).read())
        T.fetch = lambda *a: (data, 'another text'); code, said = run('check'); same(1, code, 'refused'); has('::error::', said)
        other = pack({'README.md': PAGE.encode() + b' Other'}); T.fetch = lambda *a: (other, hashlib.sha256(other).hexdigest()); code, said = run('upload'); same(1, code, 'exchanged'); has('exchanged', said)
        T.fetch = lambda *a: (None, ''); code, said = run('check'); same(0, code, 'nothing to do'); has('::notice::Nothing to upload', said); has('found=false', open(out).read())
    finally:
        os.environ.clear(); os.environ.update(kept[0]); T.fetch, T.upload, T.ai_category = kept[1:]; shutil.rmtree(folder)


spoiled(); whole(); steps()
print('thunderstore_test: ok, %d checks' % count)
