"""Verify the company approval for pre-Go-live Production resources."""
import json
from configure import PRODUCTION_HOST, machine_hash, require


def approved_budget(directory):
    path = directory / 'resource-approval.json'
    require(path.is_file() and not path.is_symlink())
    receipt = json.loads(path.read_text(encoding='utf-8'))
    require(receipt.get('machineIdSha256') == machine_hash())
    require(receipt.get('productionRuntimeApproved') is True and receipt.get('publicExposureApproved') is False)
    require(receipt.get('hostname') == PRODUCTION_HOST and receipt.get('storageProvider') == 'RustFS 1.0.7')
    stage = {'cpu': 4, 'memoryGiB': 8, 'storageGiB': 40}
    prod = receipt.get('productionBudget')
    combined = receipt.get('combinedBudget')
    require(receipt.get('stagingBudget') == stage and prod == stage)
    require(combined == {key: stage[key] + prod[key] for key in stage})
    return prod
