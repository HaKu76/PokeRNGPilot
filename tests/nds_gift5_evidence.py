"""Offline negative evidence tests for Black and White gifts."""
from nds_lab_storage import lab_runtime
import json
import ctypes as ct
from copy import deepcopy

from nds_acceptance import ROOT, ROUTES, check_gift5, check_launch5


def main():
    checked = 0
    dll = ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    launches = 0
    for key, route in json.loads(ROUTES.read_text('utf8')).items():
        if not key.startswith(('IRB', 'IRA')) or (key.split('-')[2] != '1' and
                key.split('-')[2:4] not in (['2','0'], ['2','1'], ['2','2'], ['2','3'], ['2','9'], ['2','10'])):
            continue
        check_gift5(key, route)
        if key.split('-')[2] == '1':
            for wrong in (None, 360):
                try:
                    check_gift5(key, dict(route, before_arrow=wrong))
                except ValueError:
                    checked += 1
                else:
                    raise AssertionError(f'{key} accepted a missing or late prompt check')
        if 'launch' in route:
            version = 5 if key.startswith('IRB') else 6
            check_launch5(dll, key[:4], version, route)
            launches += 1
            for index in range(10):
                altered = deepcopy(route)
                launch = altered['launch']
                if index < 7:
                    fields = launch['selection'].split()
                    fields[index] = ('2026-01-02T09:59:57' if index == 1 else '1')
                    launch['selection'] = ' '.join(fields)
                else:
                    launch['hardware'][index-7] = '1'
                try:
                    check_launch5(dll, key[:4], version, altered)
                except ValueError:
                    checked += 1
                else:
                    raise AssertionError(f'{key} accepted altered launch field {index}')
        for path, value in (
            (('checkpoints','restored','frame'), route['input_frame']+1),
            (('checkpoints','cancelled','party'), '-'),
            (('checkpoints','after','trainer'), 0),
            (('checkpoints','after','frame'), route['input_frame']),
            (('checkpoints','after','party'), '-'),
            (('checkpoints','slot8_sha256'), 'BAD'),
            (('trace',1), 'Wrong page accepted'),
            (('trace',3), 'No input'),
            (('trace',5), 'No pause'),
            (('pid',), f"{int(route['pid'],16)^1:08X}"),
            (('party_ivs',), route['party_ivs']^1),
            (('paused_tick',), 0),
        ):
            altered = deepcopy(route)
            obj = altered
            for field in path[:-1]:
                obj = obj[field]
            obj[path[-1]] = value
            try:
                check_gift5(key, altered)
            except ValueError:
                checked += 1
            else:
                raise AssertionError(f'{key} accepted altered {path}')
    if not checked:
        raise AssertionError('Missing gift records')
    print(f'Checked {launches} launches. Rejected {checked} altered gift records')


if __name__ == '__main__':
    main()
