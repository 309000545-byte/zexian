"""Compile the pinned Mihomo source in official Android embedding mode.

The upstream command-line Android target normally tries to access the
system package database. With 'cmfa', the host's VpnService handles the
package rules, so the client requires no privileged Android permissions.
"""
import os, sys, hashlib, zipfile, shutil, urllib.request, tempfile, subprocess
from pathlib import Path

VERSION='1.19.35'
SOURCE='https://codeload.github.com/MetaCubeX/mihomo/zip/refs/tags/v'+VERSION
ARCHIVE='mihomo-v'+VERSION+'-source.zip'
SHA256='158224195fb642cfa4c048b10acbc783852e87e0f46cddf4ac9c9133997e5d2a'
VENDOR='mihomo-v'+VERSION+'-go-vendor.zip'
VENDOR_SHA256='edf52160e64a7bcc0ea35284eaa711f3de10e2595ff3f3cf4775eb0d5f70f271'
GOARCH={'arm64-v8a':'arm64','armeabi-v7a':'arm','x86_64':'amd64'}
TARGET={'arm64-v8a':'aarch64-linux-android26','armeabi-v7a':'armv7a-linux-androideabi26','x86_64':'x86_64-linux-android26'}
LDFLAGS=('-s -w -buildid= -X github.com/metacubex/mihomo/constant.Version=v1.19.35-zexian '
         '-X github.com/metacubex/mihomo/constant.BuildTime=2026-12-19 '
         '-extldflags=-Wl,-z,max-page-size=16384')
def checksum(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def prepare(abis,cache,clang,out,offline=False):
    go=shutil.which('go')
    if not go:raise SystemExit('Go 1.26.12 is required to build Mihomo with cmfa support.')
    cache=cache.resolve()
    cache.mkdir(exist_ok=True,parents=True)
    out=out.resolve()
    out.mkdir(exist_ok=True,parents=True)
    archive=cache/ARCHIVE
    vendor=cache/VENDOR
    if offline and (not archive.is_file() or not vendor.is_file() or checksum(vendor)!=VENDOR_SHA256):
        raise SystemExit('Offline mode requires the verified source and Go vendor archives in deps. See the Android Source release.')
    if not archive.is_file():
        with urllib.request.urlopen(SOURCE,timeout=120) as resp,archive.with_suffix('.tmp').open('wb') as f:
            shutil.copyfileobj(resp,f)
        if checksum(archive.with_suffix('.tmp'))!=SHA256:raise SystemExit('Source archive checksum mismatch')
        archive.with_suffix('.tmp').replace(archive)
    if checksum(archive)!=SHA256:raise SystemExit('Mihomo source checksum mismatch')
    results={}
    with tempfile.TemporaryDirectory(prefix='src-',dir=out) as tmp:
        with zipfile.ZipFile(archive) as z:z.extractall(tmp)
        repo=Path(tmp)/('mihomo-'+VERSION)
        if offline:
            with zipfile.ZipFile(vendor) as z:z.extractall(repo)
        for abi in abis:
            env=os.environ.copy()
            env.pop('ZX_KEY_PASS',None)
            env.update(GOOS='android',GOARCH=GOARCH[abi],CGO_ENABLED='1',GOTOOLCHAIN='local',GOFLAGS='-mod=readonly')
            if offline:env.update(GOFLAGS='-mod=vendor',GOPROXY='off',GOWORK='off')
            if abi=='armeabi-v7a':env.update(GOARM='7')
            cc=clang.resolve().as_posix()
            env['CC']=('"'+cc+'"' if ' ' in cc else cc)+' --target='+TARGET[abi]
            env['PATH']=str(clang.parent)+os.pathsep+env['PATH']
            target=out/('mihomo-'+abi)
            print('Building Mihomo',VERSION,'(with_gvisor,cmfa)',abi,flush=True)
            subprocess.run([go,'build','-trimpath','-buildvcs=false','-tags','with_gvisor,cmfa','-ldflags',LDFLAGS,'-o',str(target),'.'],
                           cwd=repo,env=env,check=True)
            results[abi]=target
    return results
