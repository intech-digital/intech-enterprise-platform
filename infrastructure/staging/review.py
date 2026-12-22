#!/usr/bin/env python3
"""Narrow synthetic review controller. No generic remote execution or data output."""
import json
from manage import Project,exclusive,require
def run(operation):
    project=Project('/opt/intech-enterprise-platform/staging');project.validate()
    with exclusive(project):
        project.preserved();project.containers()
        if operation=='api-health':project.compose('exec','-T','-e','INTECH_HEALTH_HOST=localhost','intech-api','dotnet','Intech.Api.dll','--container-health')
        elif operation=='api-stop':project.compose('stop','--timeout','30','intech-api')
        elif operation=='api-start':project.compose('up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','90','intech-api');project.health()
        elif operation=='restart-proof':
            for service in ['intech-storage','intech-api','intech-worker']:project.compose('restart','--timeout','30',service)
            project.health()
        else:raise ValueError('Unknown review operation')
        project.preserved()
    return {'status':'PASS','operation':operation}
