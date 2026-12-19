# Retrains tagging_model.onnx (AccAi/MapTagger.cs: [acc, tech, pass] -> a map category) from the maps hand labeled on
# BeatLeader, following BeatLeader's "Map Categories" Deepnote notebook:
# - labels: the category bits of each ranked leaderboard's difficulty.type on the BeatLeader API (acc 1, tech 2,
#   midspeed 4, speed 8, extreme --extreme-bit; the other bits are traits: fitbeat 16, linear 32, bomb reset 64). A map
#   with several categories gets the highest one, like the notebook. --labels-csv (columns Id,Label) adds or overrides
#   labels, e.g. Extreme tags not on BeatLeader yet.
# - only manual labels. BeatLeader also tags maps with this model: its Tagging bot (TAGGING_BOT) filled the untagged maps in
#   runs from AUTO_TAG_START on, recorded as changes by its account, and since 2025-11-17 nominations are tagged without
#   recording a change (RatingUtils.UpdateTags). Learning those would be learning the current model's own output. A map only
#   counts if the latest change by a person setting its category explicitly (leaderboard or qualification changes: any before
#   AUTO_TAG_START with a category, one that changed it since) set the current category.
#   --include-auto keeps the model's own tags.
# - Extreme votes: --extreme-votes takes BeatLeader playlists (link or share guid) with a "which maps are Extreme" vote. A
#   vote is on a song, so it counts for the hardest (most stars) ranked difficulty among those the playlist lists: from
#   EXTREME_MIN_VOTES votes up it becomes a manual Extreme, replacing its other category (the traits stay); below, nothing
#   changes. Applied when the cache is downloaded: BeatLeaderType keeps the type before the votes, ExtremeVotes the votes.
# - votes of portaBLe's Tags page: --tag-votes takes their CSV (the page's download link, or the file). Its VotedTag, set from 2
#   votes, replaces the map's label. Kept in the cache's VotedTag column, also by --refresh; another CSV replaces them all.
# - features: acc, tech and pass ratings, from --features-db (the database the model will tag, so the boundaries follow
#   its rating scale) or, without it, the API's ratings like the notebook.
# - model: 70/15/15 stratified train/val/test split, the notebook's candidates (KNN k 1-50, SVC linear / poly 1-5 / rbf,
#   random forest and gradient boosting 1-100 trees), the best balanced accuracy on val wins (--family picks the best of
#   one family), trained on train like the notebook. The current tagging_model.onnx is a linear SVC.
#
# Usage (from the repository root):
#   python RatingAPI/Training/train_tagging_model.py --features-db wwwroot/Database.db
# Writes RatingAPI/Training/tagging_model_new.onnx (gitignored); copy it over RatingAPI/tagging_model.onnx once the report
# looks right, then rebuild RatingAPI and run the tags refresh. The API labels are cached in labeled_maps.csv (in git):
#   python RatingAPI/Training/train_tagging_model.py --cache-only --refresh --extreme-votes <playlist link> <playlist link>
# downloads them again without training.
import argparse, csv, io, os, sqlite3, sys, time, warnings
from concurrent.futures import ThreadPoolExecutor
import numpy as np
import onnxruntime as ort
import requests
from sklearn.ensemble import GradientBoostingClassifier, RandomForestClassifier
from sklearn.metrics import balanced_accuracy_score, confusion_matrix
from sklearn.model_selection import train_test_split
from sklearn.neighbors import KNeighborsClassifier
from sklearn.svm import SVC
from skl2onnx import convert_sklearn
from skl2onnx.common.data_types import FloatTensorType

warnings.filterwarnings('ignore', category=FutureWarning)

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.join(HERE, 'labeled_maps.csv')
API = 'https://api.beatleader.xyz/leaderboards?page={}&count=100&type=ranked&sortBy=timestamp&order=desc'
LEADERBOARD_API = 'https://api.beatleader.xyz/leaderboard/{}?count=0'
PLAYLIST_API = 'https://api.beatleader.xyz/v2/playlist/'
# 'Tagging bot': all its tags are this model's output on the ratings of the time
TAGGING_BOT = '296390'
# The bot's first run, 2024-06-15
AUTO_TAG_START = 1718439716
EXTREME_BIT = 128
CATEGORY_MASK = 1 | 2 | 4 | 8 | EXTREME_BIT
EXTREME_MIN_VOTES = 3


def get_json(url):
    for attempt in range(10):
        try:
            response = requests.get(url, timeout=30)
            response.raise_for_status()
            return response.json()
        except Exception:
            time.sleep(1 + attempt)
    sys.exit(f'could not download {url}')


def manual_type(id_, type_):
    # Whether a person set the current category. Since AUTO_TAG_START a change keeping the category may only resubmit the auto
    # tag, so only the ones changing it count.
    lb = get_json(LEADERBOARD_API.format(id_))
    changes = (lb.get('changes') or []) + ((lb.get('qualification') or {}).get('changes') or [])
    changes = [c for c in changes if str(c['playerId']) != TAGGING_BOT and c['newType'] & CATEGORY_MASK and (c['timeset'] < AUTO_TAG_START
               or (c['oldType'] & CATEGORY_MASK) != (c['newType'] & CATEGORY_MASK))]
    if not changes:
        return False
    return (max(changes, key=lambda c: c['timeset'])['newType'] & CATEGORY_MASK) == (type_ & CATEGORY_MASK)


def fetch_votes(playlist):
    # The songs of the playlist's latest vote, with their votes
    guid = playlist.rstrip('/').split('/')[-1]
    id_ = get_json(f'{PLAYLIST_API}guid/{guid}')['id']
    polls = get_json(f'{PLAYLIST_API}{id_}/votes?guid={guid}')
    if not polls:
        sys.exit(f'no vote on playlist {playlist}')
    # The list only has each vote's top songs
    return get_json(f'{PLAYLIST_API}{id_}/votes/{max(p["id"] for p in polls)}?guid={guid}')['options']


def apply_extreme_votes(maps, songs):
    by_hash = {}
    for m in maps:
        by_hash.setdefault(m['Hash'], []).append(m)
    tagged = 0
    for song in songs:
        listed = {(d['name'].lower(), d['characteristic'].lower()) for d in song['difficulties']}
        ranked = [m for m in by_hash.get(song['hash'].lower(), []) if (m['Difficulty'].lower(), m['Mode'].lower()) in listed]
        if not ranked:
            print(f'  not ranked, skipped: {song["songName"]} ({song["votes"]} votes)')
            continue
        m = max(ranked, key=lambda m: m['Stars'])
        m['ExtremeVotes'] = max(m['ExtremeVotes'], song['votes'])
        if song['votes'] >= EXTREME_MIN_VOTES:
            m['Type'] = m['Type'] & ~CATEGORY_MASK | EXTREME_BIT
            m['Manual'] = 1
            tagged += 1
    print(f'{len(songs)} songs voted on, {tagged} tagged Extreme ({EXTREME_MIN_VOTES} votes or more)')


def fetch_maps(vote_playlists):
    songs = [song for playlist in vote_playlists for song in fetch_votes(playlist)]
    maps, page = [], 1
    while True:
        data = get_json(API.format(page))
        if not data['data']:
            break
        for m in data['data']:
            d = m['difficulty']
            maps.append({'Id': m['id'], 'Type': d['type'], 'AccRating': d['accRating'] or 0, 'TechRating': d['techRating'] or 0,
                         'PassRating': d['passRating'] or 0, 'Name': f"{m['song']['name']} ({d['difficultyName']}, {d['modeName']})",
                         'Hash': m['song']['hash'].lower(), 'Difficulty': d['difficultyName'], 'Mode': d['modeName'],
                         'Stars': d['stars'] or 0, 'BeatLeaderType': d['type'], 'ExtremeVotes': 0})
        print(f'\rdownloaded {len(maps)} / {data["metadata"]["total"]}', end='')
        page += 1
    print()
    with ThreadPoolExecutor(8) as pool:
        for k, (m, manual) in enumerate(zip(maps, pool.map(lambda m: manual_type(m['Id'], m['Type']), maps))):
            m['Manual'] = int(manual)
            print(f'\rchecked the tag history of {k + 1} / {len(maps)}', end='')
    print()
    if songs:
        apply_extreme_votes(maps, songs)
    voted = {r['Id']: r.get('VotedTag', '') for r in read_cache()}
    for m in maps:
        m['VotedTag'] = voted.get(m['Id'], '')
    write_cache(maps)
    return maps


def write_cache(rows):
    with open(CACHE, 'w', newline='', encoding='utf-8') as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]))
        w.writeheader()
        w.writerows(rows)


def read_cache():
    if not os.path.exists(CACHE):
        return []
    with open(CACHE, newline='', encoding='utf-8') as f:
        return list(csv.DictReader(f))


def apply_tag_votes(source, known):
    # Puts the voted tags in the cache, instead of the previous ones
    if source.startswith(('http://', 'https://')):
        response = requests.get(source, timeout=60)
        response.raise_for_status()
        text = response.content.decode('utf-8-sig')
    else:
        with open(source, newline='', encoding='utf-8-sig') as f:
            text = f.read()
    reader = csv.DictReader(io.StringIO(text))
    if not {'Id', 'VotedTag'} <= set(reader.fieldnames or []):
        sys.exit(f'{source} has no Id and VotedTag columns: not the votes of the Tags page')
    voted = {r['Id']: r['VotedTag'] for r in reader if r['VotedTag']}
    if set(voted.values()) - set(known):
        sys.exit(f'unknown tags in {source}: {set(voted.values()) - set(known)}')
    rows = read_cache()
    for r in rows:
        r['VotedTag'] = voted.pop(r['Id'], '')
    write_cache(rows)
    print(f'{sum(r["VotedTag"] != "" for r in rows)} tags from the votes of {source}'
          + (f', {len(voted)} on maps that are not in the cache skipped (--refresh adds new ranked maps)' if voted else ''))


def load_maps(refresh, vote_playlists):
    if not refresh and os.path.exists(CACHE):
        rows = read_cache()
        if rows and 'Manual' in rows[0]:
            return [{**r, **{k: int(r[k]) for k in ('Type', 'Manual')},
                     **{k: float(r[k]) for k in ('AccRating', 'TechRating', 'PassRating')}} for r in rows]
        print(f'{CACHE} has no tag history, downloading again')
    return fetch_maps(vote_playlists)


def label(type_, bits):
    # The highest category bit, like the notebook (speed over midspeed over tech over acc; extreme over all)
    found = [name for name, bit in sorted(bits.items(), key=lambda b: b[1]) if type_ & bit]
    return (found[-1] if found else None), len(found)


def candidates(family):
    c = []
    if family in (None, 'knn'):
        c += [(f'KNN k={k}', KNeighborsClassifier(n_neighbors=k)) for k in range(1, 51)]
    if family in (None, 'svm'):
        c += [('SVC linear', SVC(kernel='linear', random_state=42))]
        c += [(f'SVC poly degree={d}', SVC(kernel='poly', degree=d, random_state=42)) for d in range(1, 6)]
        c += [('SVC rbf', SVC(kernel='rbf', random_state=42))]
    if family in (None, 'rf'):
        c += [(f'random forest {n} trees', RandomForestClassifier(n_estimators=n, random_state=42)) for n in range(1, 101)]
    if family in (None, 'gbt'):
        c += [(f'gradient boosting {n} trees', GradientBoostingClassifier(n_estimators=n, random_state=42)) for n in range(1, 101)]
    return c


def onnx_predict(model_path, x):
    s = ort.InferenceSession(model_path)
    return s.run([s.get_outputs()[0].name], {'float_input': x.astype(np.float32)})[0].astype(str)


def print_confusion(title, rows, truth, pred, classes):
    print(f'\n{title} (rows {rows}, columns new)')
    print(' ' * 10 + ''.join(f'{c:>10}' for c in classes))
    for c, row in zip(classes, confusion_matrix(truth, pred, labels=classes)):
        print(f'{c:>10}' + ''.join(f'{v:10d}' for v in row))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--features-db', help='database whose ratings the model learns and tags (default: the API ratings)')
    ap.add_argument('--labels-csv', help='extra hand labels (columns Id,Label), override the API ones')
    ap.add_argument('--extreme-votes', nargs='+', default=[], metavar='PLAYLIST',
                    help='BeatLeader playlists (link or share guid) voting on the Extreme maps, read when the labels are downloaded')
    ap.add_argument('--tag-votes', metavar='CSV', help="votes of portaBLe's Tags page: the link of its download, or the file")
    ap.add_argument('--cache-only', action='store_true', help='download the labels (if needed) and stop before training')
    ap.add_argument('--extreme-bit', type=int, default=EXTREME_BIT, help="difficulty.type bit of Extreme on BeatLeader (0: none)")
    ap.add_argument('--refresh', action='store_true', help='download the labels again')
    ap.add_argument('--include-auto', action='store_true', help="also learn the tags BeatLeader's auto tagging set")
    ap.add_argument('--family', choices=['knn', 'svm', 'rf', 'gbt'], help='only this model family')
    ap.add_argument('--old-model', default=os.path.join(HERE, '..', 'tagging_model.onnx'))
    ap.add_argument('--out', default=os.path.join(HERE, 'tagging_model_new.onnx'))
    ap.add_argument('--changed', type=int, default=25, help='maps that change category to list')
    a = ap.parse_args()

    bits = {'acc': 1, 'tech': 2, 'midspeed': 4, 'speed': 8}
    if a.extreme_bit:
        bits['extreme'] = a.extreme_bit
    if a.extreme_votes and not a.refresh and os.path.exists(CACHE):
        sys.exit('--extreme-votes is applied when the labels are downloaded: add --refresh')
    maps = load_maps(a.refresh, a.extreme_votes)
    if a.tag_votes:
        apply_tag_votes(a.tag_votes, bits)
        maps = load_maps(False, [])
    maps = {m['Id']: m for m in maps}
    labels, multi, auto = {}, 0, 0
    for i, m in maps.items():
        lab, n = label(m['Type'], bits)
        if m.get('VotedTag'):
            labels[i] = m['VotedTag']
        elif lab and not m['Manual'] and not a.include_auto:
            auto += 1
        elif lab:
            labels[i] = lab
            multi += n > 1
    print(f'{len(maps)} ranked maps on BeatLeader, {len(labels)} labeled ({multi} with several categories, highest kept), '
          + (f'{auto} auto tagged skipped' if not a.include_auto else 'auto tags included'))
    if a.cache_only:
        print('manual labels: ' + ', '.join(f'{c} {sum(v == c for v in labels.values())}' for c in bits))
        return
    if a.labels_csv:
        with open(a.labels_csv, newline='', encoding='utf-8') as f:
            hand = {r['Id'].strip(): r['Label'].strip().lower() for r in csv.DictReader(f)}
        unknown = set(hand.values()) - set(bits)
        if unknown:
            sys.exit(f'unknown labels in {a.labels_csv}: {unknown} (known: {", ".join(bits)})')
        labels.update(hand)
        print(f'{len(hand)} labels from {a.labels_csv}')

    if a.features_db:
        c = sqlite3.connect(f'file:{a.features_db}?mode=ro', uri=True)
        ratings = {r[0]: r[1:] for r in c.execute('select Id, AccRating, TechRating, PassRating, Name, DifficultyName '
                                                  'from Leaderboards where AccRating > 0 or PassRating > 0')}
        c.close()
    else:
        ratings = {i: (m['AccRating'], m['TechRating'], m['PassRating'], m['Name'], '') for i, m in maps.items()
                   if m['AccRating'] > 0 or m['PassRating'] > 0}
    missing = [i for i in labels if i not in ratings]
    if missing:
        print(f'{len(missing)} labeled maps without ratings skipped')
    ids = sorted(i for i in labels if i in ratings)
    x = np.array([ratings[i][:3] for i in ids], dtype=np.float32)
    y = np.array([labels[i] for i in ids])
    classes = [c for c in bits if c in set(y)]
    counts = {c: int(np.sum(y == c)) for c in classes}
    print(f'training maps: {counts}')
    small = [c for c, n in counts.items() if n < 7]
    if small:
        sys.exit(f'too few maps labeled {small} for a stratified 70/15/15 split (7 at least, many more to learn it)')

    x_temp, x_test, y_temp, y_test = train_test_split(x, y, test_size=0.15, stratify=y, random_state=42)
    x_train, x_val, y_train, y_val = train_test_split(x_temp, y_temp, test_size=0.15 / 0.85, stratify=y_temp, random_state=42)

    best, best_name, best_acc = None, None, -1
    for name, model in candidates(a.family):
        model.fit(x_train, y_train)
        acc = balanced_accuracy_score(y_val, model.predict(x_val))
        if acc > best_acc:
            best, best_name, best_acc = model, name, acc
    test_acc = balanced_accuracy_score(y_test, best.predict(x_test))
    print(f'\nbest: {best_name}, val balanced accuracy {best_acc:.3f}, test {test_acc:.3f}')
    old_test = onnx_predict(a.old_model, x_test)
    print(f'current model on the same test maps: {balanced_accuracy_score(y_test, old_test):.3f}'
          + (' (it never says extreme there)' if 'extreme' in classes and 'extreme' not in old_test else ''))
    print_confusion('Test maps', 'label', y_test, best.predict(x_test), classes)

    # Same interface as the original: input "float_input" [N, 3], first output the string label (zipmap off so the second
    # output is a plain probabilities tensor)
    onx = convert_sklearn(best, initial_types=[('float_input', FloatTensorType([None, 3]))], options={id(best): {'zipmap': False}})
    with open(a.out, 'wb') as f:
        f.write(onx.SerializeToString())
    print(f'\nwrote {a.out} ({os.path.getsize(a.out) // 1024} KB)')

    # Every rated map: the export against scikit-learn, then what the tags refresh would change
    all_ids = sorted(ratings)
    x_all = np.array([ratings[i][:3] for i in all_ids], dtype=np.float32)
    new = onnx_predict(a.out, x_all)
    mismatch = int(np.sum(new != best.predict(x_all)))
    print(f'ONNX vs scikit-learn on {len(all_ids)} maps: {mismatch} differ' + (' (float32 rounding near a boundary)' if mismatch else ''))
    if mismatch > len(all_ids) * 0.005:
        sys.exit('ONNX export disagrees with scikit-learn')
    old = onnx_predict(a.old_model, x_all)
    all_classes = list(bits)
    print(f'current model vs new model on every rated map: {np.mean(old == new) * 100:.1f}% agree')
    for name, v in (('current', old), ('new', new)):
        print(f'{name:>8}: ' + ', '.join(f'{c} {int(np.sum(v == c))}' for c in all_classes))
    print_confusion('Every rated map', 'current model', old, new, all_classes)
    changed = [k for k in range(len(all_ids)) if old[k] != new[k]]
    if changed and a.changed:
        print(f'\nFirst {min(a.changed, len(changed))} of {len(changed)} maps tagged differently (acc / tech / pass):')
        for k in changed[:a.changed]:
            r = ratings[all_ids[k]]
            print(f'  {old[k]:>8} -> {new[k]:<8} {r[0]:5.2f} {r[1]:5.2f} {r[2]:5.2f}  {r[3]} {r[4]}')


if __name__ == '__main__':
    main()
