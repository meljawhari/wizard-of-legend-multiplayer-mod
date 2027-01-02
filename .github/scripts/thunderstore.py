"""Puts the package for mod managers, which lies at a release on GitHub, onto Thunderstore. Builds nothing. Run by .github/workflows/thunderstore.yml.

  thunderstore.py check  <tag> <file>   downloads the package of this release into <file> and looks into it. Writes found=true or found=false for the next step
  thunderstore.py upload <tag> <file>   looks into it once more and uploads it

A release without the file for-Thunderstore-only.zip is no fault: nothing is uploaded then. So whoever makes the release decides by attaching it.
From the environment: GITHUB_REPOSITORY (owner/name), GITHUB_TOKEN (only to read the release), and for the upload THUNDERSTORE_TOKEN (never printed) and THUNDERSTORE_TEAM (a variable or a secret; GitHub shows a secret as ***).
Exit 0 good or nothing to do, 1 something is wrong: the last line says what, and what to do. Only Python's own library. Test: thunderstore_test.py"""
import base64, hashlib, io, json, os, re, struct, sys, urllib.error, urllib.request, zipfile

ASSET = 'for-Thunderstore-only.zip'
COMMUNITY = 'wizard-of-legend'
NAME = 'Online_Multiplayer'
LOADER = re.compile(r'Modding_Council-BepInExPack_of_Legend-\d+\.\d+\.\d+')
SHOP = 'https://thunderstore.io'
GITHUB = 'https://api.github.com'
MOST = 20 * 1024 * 1024
ROOT = {'manifest.json', 'README.md', 'icon.png'}
MOD = {'plugins/' + n for n in ('WolMultiplayer.dll', 'LiteNetLib.dll', 'System.Runtime.Serialization.dll', 'WolMultiplayer-LICENSE.txt', 'WolMultiplayer-THIRD-PARTY-NOTICES.md')}
MADE_WITH_AI = 'texts were written with Claude Code'   # the shop's rule; make-release.ps1 asks for the same words
AI = 'ai-generated'   # the shop's category for it, in the communities that have one
PICTURE = re.compile(r'plugins/WolHud/\w+\.png')


class Wrong(Exception):
    """What is wrong, in words for a person."""


class NoRedirect(urllib.request.HTTPRedirectHandler):
    """A request with a token is never sent on to another address."""
    def redirect_request(self, *a): return None


def ask(url, token='', body=None, method=None, headers=None):
    """(status, headers, bytes). An answer that says no is an answer too."""
    h = {'User-Agent': 'mod-release-upload', **(headers or {})}
    if token: h['Authorization'] = 'Bearer ' + token
    if isinstance(body, dict): body = json.dumps(body).encode(); h['Content-Type'] = 'application/json'
    opener = urllib.request.build_opener(NoRedirect) if token else urllib.request.build_opener()
    try:
        with opener.open(urllib.request.Request(url, data=body, headers=h, method=method), timeout=120) as r: return r.status, r.headers, r.read(MOST + 1)
    except urllib.error.HTTPError as e: return e.code, e.headers, e.read(100000)
    except OSError as e: raise Wrong('No answer from %s (%s). Try again later: open this run and choose "Re-run jobs".' % (url.split('/')[2], type(e).__name__))


def package_of(release, tag):
    """The asset, or None if this release is not for Thunderstore."""
    if release.get('draft') or release.get('tag_name') != tag: raise Wrong('GitHub gave another release than %s.' % tag)
    mine = [a for a in release.get('assets', []) if a['name'] == ASSET]
    alike = [a['name'] for a in release.get('assets', []) if a['name'] != ASSET and 'thunderstore' in a['name'].lower()]
    if len(mine) > 1: raise Wrong('%s lies at the release %d times.' % (ASSET, len(mine)))
    if not mine and alike: raise Wrong('The release has "%s", but the file must be called %s.' % (alike[0], ASSET))
    return mine[0] if mine else None


def faults(data, tag, repository, said):
    """Everything that is wrong with the package. said: the text of the release."""
    out = []
    if len(data) > MOST: return ['it is larger than %d MB' % (MOST // 1024 // 1024)]
    own = hashlib.sha256(data).hexdigest()
    if own not in said.lower(): out.append('the text of the release does not name its SHA-256 (%s), so it is another file than the one that was checked' % own)
    try: z = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile: return out + ['it is no zip file']
    with z:
        names = [i.filename for i in z.infolist()]
        if len(set(names)) != len(names): out.append('a name is in it twice')
        out += ['%s is missing' % n for n in sorted((ROOT | MOD) - set(names))]
        out += ['%s does not belong in it' % n for n in names if n not in ROOT | MOD and not PICTURE.fullmatch(n)]
        if sum(i.file_size for i in z.infolist()) > 3 * MOST: return out + ['it is far too large when unpacked']
        if not ROOT <= set(names): return out
        try: text = {n: z.read(n) for n in ROOT}; bad = z.testzip()
        except (zipfile.BadZipFile, RuntimeError, NotImplementedError, OSError): return out + ['a file in it is damaged']
        if bad: return out + ['%s is damaged' % bad]
    out += manifest_faults(text['manifest.json'], tag, repository)
    icon = text['icon.png']
    if icon[:8] != b'\x89PNG\r\n\x1a\n' or len(icon) < 24 or struct.unpack('>II', icon[16:24]) != (256, 256): out.append('icon.png is no PNG of 256x256')
    try: page = text['README.md'].decode('utf-8')
    except UnicodeDecodeError: return out + ['README.md is not UTF-8']
    if page.startswith('\ufeff'): out.append('README.md begins with a BOM')
    if MADE_WITH_AI not in page: out.append('README.md does not say that the mod was made with AI, which the rules of Thunderstore ask for')
    if re.search(r'<[A-Z]+>', page): out.append('README.md has a place that was not filled in')
    return out


def manifest_faults(data, tag, repository):
    try: m = json.loads(data.decode('utf-8'))
    except ValueError: return ['manifest.json cannot be read']
    if not isinstance(m, dict): return ['manifest.json cannot be read']
    out = []
    if m.get('name') != NAME: out.append('manifest.json has the name %r, not %s: that would be a new package' % (m.get('name'), NAME))
    if 'v%s' % m.get('version_number') != tag: out.append('manifest.json says version %s, the release is %s' % (m.get('version_number'), tag))
    if m.get('website_url') != 'https://github.com/' + repository: out.append('it was made for %s, not for this repository' % m.get('website_url'))
    about = m.get('description')
    if not isinstance(about, str) or not 0 < len(about) <= 250: out.append('the description must have 1 to 250 characters')
    needs = m.get('dependencies')
    if not isinstance(needs, list) or len(needs) != 1 or not LOADER.fullmatch(str(needs[0])): out.append('it must depend on BepInExPack_of_Legend and nothing else')
    return out


def fetch(tag, repository, token='', github=GITHUB):
    """(bytes of the package or None, text of the release)"""
    if not re.fullmatch(r'v\d+\.\d+\.\d+', tag): raise Wrong('"%s" is no tag of a release. It looks like v1.9.2.' % tag)
    status, _, data = ask('%s/repos/%s/releases/tags/%s' % (github, repository, tag), token)
    if status != 200: raise Wrong('GitHub has no published release %s (answer %d).' % (tag, status))
    release = json.loads(data); asset = package_of(release, tag)
    if asset is None: return None, ''
    url = asset['browser_download_url']
    if github == GITHUB and not url.startswith('https://github.com/%s/releases/download/%s/' % (repository, tag)): raise Wrong('The address of %s is not at this release.' % ASSET)
    status, _, data = ask(url)
    if status != 200 or len(data) != asset['size']: raise Wrong('%s could not be downloaded whole (answer %d, %d of %d bytes). Choose "Re-run jobs".' % (ASSET, status, len(data), asset['size']))
    return data, release.get('body') or ''


def words(data):
    """What the shop answered, short."""
    return ' '.join(data.decode('utf-8', 'replace').split())[:400]


def ai_category(shop=SHOP):
    """(categories for the package, a sentence for the summary). Our community had none on 2 January 2027. Never a reason not to upload."""
    first = url = '%s/api/experimental/community/%s/category/' % (shop, COMMUNITY); without = 'Uploaded without the category "AI Generated": %s. The README says it.'
    try:
        for _ in range(20):   # pages
            status, _, data = ask(url)
            if status != 200: return [], without % ('Thunderstore did not say which ones there are (answer %d)' % status)
            answer = json.loads(data)
            if any(c['slug'] == AI for c in answer['results']): return [AI], 'With the category "AI Generated".'
            url = (answer.get('pagination') or answer).get('next_link')
            if not url: return [], without % 'this community has none'
            if not url.startswith(first): break
    except (Wrong, ValueError, KeyError, TypeError, AttributeError): pass
    return [], without % 'Thunderstore did not say which ones there are'


def upload(data, tag, team, token, categories=(), shop=SHOP):
    """The address of the package's page."""
    if not token: raise Wrong('Nothing was uploaded: the secret THUNDERSTORE_TOKEN is missing. Settings, "Secrets and variables", "Actions", tab "Secrets", "New repository secret".')
    if not team: raise Wrong('Nothing was uploaded: THUNDERSTORE_TEAM is missing, both as a variable and as a secret. Settings, "Secrets and variables", "Actions", tab "Variables", "New repository variable": the name of the team on Thunderstore.')
    if not re.fullmatch(r'[A-Za-z0-9](\w*[A-Za-z0-9])?', team, re.A): raise Wrong('Nothing was uploaded: what stands in THUNDERSTORE_TEAM (%d characters) is no name of a team. That has only letters, digits and "_", with no "_" at its ends. Type it in again: the name alone, no address and no blank.' % len(team))
    version = tag[1:]; api = shop + '/api/experimental/'
    taken = 'Nothing was uploaded: Thunderstore has version %s of %s already, and a version can never be changed there. If this was a second try, all is well. Otherwise make a release with the next number.' % (version, NAME)
    if ask('%spackage/%s/%s/%s/' % (api, team, NAME, version))[0] == 200: raise Wrong(taken)

    def step(what, path, body):
        status, _, answer = ask(api + path, token, body, 'POST')
        if status in (200, 201): return json.loads(answer)
        said = words(answer)
        if status == 401 or 'token' in said.lower(): raise Wrong('Thunderstore does not accept the key (answer %d). Make a new service account in the team there, and put its key into the secret THUNDERSTORE_TOKEN.' % status)
        if 'already exists' in said: raise Wrong(taken)
        if status == 403 or 'author_name' in said or 'privileges' in said or 'member of team' in said: raise Wrong('The key may not upload for the team that THUNDERSTORE_TEAM names (answer %d: %s). The service account must belong to this team, and the name must be spelled as on Thunderstore.' % (status, said))
        raise Wrong('Thunderstore refused %s (answer %d: %s).' % (what, status, said))

    begun = step('the beginning of the upload', 'usermedia/initiate-upload/', {'filename': ASSET, 'file_size_bytes': len(data)})
    uuid = begun['user_media']['uuid']
    if not re.fullmatch(r'[0-9a-fA-F-]{36}', uuid): raise Wrong('Thunderstore gave an answer that this script does not know.')
    parts = []
    for p in begun['upload_urls']:
        piece = data[p['offset']:p['offset'] + p['length']]
        if shop == SHOP and not p['url'].startswith('https://'): raise Wrong('Thunderstore gave an address that is not safe.')
        status, headers, _ = ask(p['url'], '', piece, 'PUT', {'Content-MD5': base64.b64encode(hashlib.md5(piece).digest()).decode(), 'Content-Type': 'application/octet-stream'})
        if status not in (200, 201) or not headers.get('ETag'):
            ask('%susermedia/%s/abort-upload/' % (api, uuid), token, {}, 'POST')
            raise Wrong('The file did not arrive at Thunderstore (answer %d). Nothing is published. Choose "Re-run jobs".' % status)
        parts.append({'ETag': headers['ETag'], 'PartNumber': p['part_number']})
    step('the end of the upload', 'usermedia/%s/finish-upload/' % uuid, {'parts': parts})
    done = step('the package', 'submission/submit/', {'author_name': team, 'communities': [COMMUNITY], 'categories': [], 'community_categories': {COMMUNITY: list(categories)} if categories else {}, 'has_nsfw_content': False, 'upload_uuid': uuid})
    if done.get('package_version', {}).get('version_number') != version: raise Wrong('Thunderstore took the package, but does not name version %s. Look at the page.' % version)
    return '%s/c/%s/p/%s/%s/' % (shop, COMMUNITY, team, NAME)


def tell(name, line):
    if os.environ.get(name):
        with open(os.environ[name], 'a', encoding='utf-8') as f: f.write(line + '\n')


def main(a):
    if len(a) != 3 or a[0] not in ('check', 'upload'): print(__doc__); return 2
    what, tag, file = a; repository = os.environ.get('GITHUB_REPOSITORY', '')
    try:
        data, said = fetch(tag, repository, os.environ.get('GITHUB_TOKEN', ''))
        if data is None:
            tell('GITHUB_OUTPUT', 'found=false'); line = 'Nothing to upload: %s has no file %s, so this version is not for Thunderstore.' % (tag, ASSET)
            print('::notice::' + line); tell('GITHUB_STEP_SUMMARY', line); return 0
        wrong = faults(data, tag, repository, said)
        if wrong: raise Wrong('%s of %s is not uploaded: %s. Make it anew with scripts/make-release.ps1.' % (ASSET, tag, '; '.join(wrong[:6])))
        if what == 'check':
            with open(file, 'wb') as f: f.write(data)
            tell('GITHUB_OUTPUT', 'found=true'); line = 'The package of %s is good: %d bytes, SHA-256 %s.' % (tag, len(data), hashlib.sha256(data).hexdigest())
        else:
            with open(file, 'rb') as f:
                if f.read() != data: raise Wrong('The package at the release was exchanged while this ran. Choose "Re-run jobs".')
            categories, about = ai_category()
            page = upload(data, tag, os.environ.get('THUNDERSTORE_TEAM', '').strip(), os.environ.get('THUNDERSTORE_TOKEN', '').strip(), categories)
            line = 'Uploaded version %s. Its page: %s (if *** stands in the address, that is the name of your team, which GitHub hides). All mods of the game: %s/c/%s/' % (tag[1:], page, SHOP, COMMUNITY) + ' ' + about
        print('::notice::' + line); tell('GITHUB_STEP_SUMMARY', line); return 0
    except Wrong as e:
        line = ' '.join(str(e).split()); print('::error::' + line); tell('GITHUB_STEP_SUMMARY', line); return 1


if __name__ == '__main__': sys.exit(main(sys.argv[1:]))
