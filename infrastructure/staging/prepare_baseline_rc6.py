#!/usr/bin/env python3
"""Record the operator-approved Staging RC.6 baseline without replacing the original."""
import collections
import hashlib
import json
from configure import require, write
from manage import PRESERVATION_FIELDS, Project, ROOT, SUPPLEMENT_NAME, exclusive, execute, inspect, preservation_value


def observed_drift(baseline, current):
    counts = collections.Counter()
    for before in baseline:
        after = current[before['id']]
        for field in PRESERVATION_FIELDS:
            if preservation_value(field, before[field]) == preservation_value(field, after[field]):
                continue
            require(field in {'startedAt', 'networks'})
            counts[field] += 1
            if field == 'networks':
                require(before[field].keys() == after[field].keys())
                for key, network in before[field].items():
                    updated = after[field][key]
                    require(network.keys() == updated.keys())
                    for name in network:
                        if network[name] != updated[name]:
                            require(name in {'EndpointID', 'MacAddress', 'IPAddress'})
                            counts[name] += 1
    return dict(counts)


def main():
    project = Project(ROOT/'staging')
    with exclusive(project):
        project.validate()
        project.health()
        project.runtime()
        project.resource_check()
        original = (ROOT/'existing-systems-baseline.json').read_bytes()
        baseline = json.loads(original)['containers']['output']
        ids = execute(['docker', 'ps', '-aq', '--no-trunc'], project.env).decode().splitlines()
        external = [c for c in inspect(ids) if c['project'] != project.name]
        changed = observed_drift(baseline, {c['id']: c for c in external})
        require(changed == {'startedAt':12,'networks':12,'EndpointID':12,'MacAddress':12,'IPAddress':5})
        target = project.directory/'evidence'/SUPPLEMENT_NAME
        require(target.parent.resolve()==target.parent)
        data = {'version':'v0.1.0-rc.6', 'instance':project.instance, 'originalSha256':hashlib.sha256(original).hexdigest(),
                'approvedHistoricalDrift':changed, 'containers':{'output':external}}
        if target.exists():
            require(not target.is_symlink() and target.stat().st_uid==0 and target.stat().st_mode&0o077==0)
            require(json.loads(target.read_bytes())==data)
        else:
            write(target, json.dumps(data, indent=2))
        print(json.dumps({'status':'PASS','compared':len(external),'baselineSha256':hashlib.sha256(target.read_bytes()).hexdigest()}))


if __name__ == '__main__':
    main()
