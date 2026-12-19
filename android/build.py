"""Build Zexian with JDK 21 and the official Android SDK. No Android Studio required."""
import argparse, os, sys, subprocess, shutil, zipfile, gzip, hashlib, tempfile, urllib.request
from pathlib import Path
root=Path(__file__).resolve().parent
os.chdir(root)
triples={'arm64-v8a':'aarch64-linux-android26','armeabi-v7a':'armv7a-linux-androideabi26','x86_64':'x86_64-linux-android26'}
artifacts={
 'arm64-v8a':('arm64-v8','e4392f29e9f9858772570c5bac5e5e21d64e8cd7794759c2fdffad17a3201824'),
 'x86_64':('amd64','b1ebbd021eef483d04395cd51178ac2e875f31aeabb6325fbcc9bed852f21692'),
 'armeabi-v7a':('armv7','d11dd4bca33ef7e4c1d09a990e2c03a3f0105300946c73bb7fc840c35d89e08f')
}
yaml_sha='e6682acf1ace77508ef13649cbf4f8d09d2cf5457bdb61d25ffb6ac0233d78dd'
def hashof(f):
    with open(f,'rb') as src:return hashlib.file_digest(src,'sha256').hexdigest()
def fetch(url,folder,digest):
    f=folder/url.split('/')[-1]
    if not f.exists():
        f.parent.mkdir(parents=True,exist_ok=True)
        print('Fetching',f.name,flush=True)
        with urllib.request.urlopen(url,timeout=90) as response,f.with_suffix('.tmp').open('wb') as out:shutil.copyfileobj(response,out)
        if hashof(f.with_suffix('.tmp'))!=digest:raise SystemExit('Bad download checksum '+f.name)
        f.with_suffix('.tmp').replace(f)
    if hashof(f)!=digest:raise SystemExit('Dependency checksum mismatch '+str(f))
    return f
def tool(base,n):
    return base/(n+('.exe' if os.name=='nt' else ''))
def execute(*args):
    subprocess.run([str(a) for a in args],check=True)
def main():
    p=argparse.ArgumentParser()
    p.add_argument('--abi',default='all',choices=['all']+list(triples))
    p.add_argument('--output',type=Path,default=Path('build/Zexian.apk'))
    p.add_argument('--cache',type=Path,default=Path('deps'))
    p.add_argument('--key',type=Path,help='Private PKCS12 key. Pass the password through ZX_KEY_PASS.')
    p.add_argument('--alias',default='zexian')
    opt=p.parse_args()
    if opt.key and not os.getenv('ZX_KEY_PASS'):raise SystemExit('Set ZX_KEY_PASS to sign an APK.')
    sdk=Path(os.environ.get('ANDROID_SDK_ROOT') or os.environ['ANDROID_HOME'])
    jdk=Path(os.environ['JAVA_HOME'])/'bin'
    jar=sdk/'platforms/android-36/android.jar'
    bt=sdk/'build-tools/36.0.0'
    llvm=sdk/'ndk/28.2.13676358/toolchains/llvm/prebuilt'
    host={'linux':'linux-x86_64','win32':'windows-x86_64','darwin':'darwin-x86_64'}[sys.platform]
    clang=tool(llvm/host/'bin','clang')
    if not (jar.exists() and clang.exists() and (bt/'lib/d8.jar').exists()):raise SystemExit('Install Android platform 36, Build Tools 36.0.0 and NDK r28c.')
    abis=list(triples) if opt.abi=='all' else [opt.abi]
    yaml=fetch('https://repo.maven.apache.org/maven2/org/yaml/snakeyaml/2.5/snakeyaml-2.5.jar',opt.cache,yaml_sha)
    libs={}
    for abi in abis:
        cpu,sha=artifacts[abi]
        libs[abi]=fetch('https://github.com/MetaCubeX/mihomo/releases/download/v1.19.35/mihomo-android-'+cpu+'-v1.19.35.gz',opt.cache,sha)
    for name,sha in [('geosite','0b8c7c4d9773471991dd65737fdb16f3bf1baf2512c8b764d4c235318f01b7c6'),('geoip','aa4ca144d92cb78fe57d5dec51a18968e09513cbd56e525cb994808ab272eab7')]:
        if hashof(Path('assets')/(name+'.mrs'))!=sha:raise SystemExit('Rule data checksum mismatch')
    dest=opt.output.absolute()
    dest.parent.mkdir(parents=True,exist_ok=True)
    build=root/'build'
    build.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=build) as stage:
        stage=Path(stage)
        for n in ['generated','classes','dex']:(stage/n).mkdir()
        print('Compiling resources',flush=True)
        aapt=tool(bt,'aapt2')
        execute(aapt,'compile','--dir','res','-o',stage/'res.zip')
        execute(aapt,'link','-I',jar,'--manifest','AndroidManifest.xml','--java',stage/'generated','-A','assets',
            '--min-sdk-version','26','--target-sdk-version','36','-o',stage/'raw.apk',stage/'res.zip')
        java=tool(jdk,'java')
        sources=sorted(Path('src').rglob('*.java'))+sorted((stage/'generated').rglob('*.java'))
        execute(tool(jdk,'javac'),'-encoding','UTF-8','-source','8','-target','8','-Xlint:-options',
            '-bootclasspath',jar,'-cp',str(yaml)+os.pathsep+str(bt/'core-lambda-stubs.jar'),'-d',stage/'classes',*sources)
        with zipfile.ZipFile(stage/'app.jar','w') as z:
            for item in (stage/'classes').rglob('*.class'):z.write(item,item.relative_to(stage/'classes').as_posix())
            with zipfile.ZipFile(yaml) as dep:
                for n in dep.namelist():
                    if n.startswith('org/yaml/') and n.endswith('.class'):z.writestr(n,dep.read(n))
        print('Converting to DEX',flush=True)
        execute(java,'-Xmx1024m','-cp',bt/'lib/d8.jar','com.android.tools.r8.D8','--release','--min-api','26',
            '--lib',jar,'--output',stage/'dex',stage/'app.jar')
        with zipfile.ZipFile(stage/'raw.apk','a',compression=zipfile.ZIP_DEFLATED,compresslevel=5) as out:
            for dex in (stage/'dex').glob('*.dex'):out.write(dex,dex.name)
            for abi in abis:
                print('Packaging',abi,flush=True)
                shared=stage/'libzxlaunch.so'
                execute(clang,'--target='+triples[abi],'-std=c11','-D_GNU_SOURCE','-fPIC','-O2','-fstack-protector-strong',
                    '-Wall','-Wextra','-Werror','-fvisibility=hidden','-Wl,-z,max-page-size=16384,-z,relro,-z,now',
                    '-Wl,--no-undefined','-Wl,-soname,libzxlaunch.so','-shared','-s','native/launch.c','-o',shared)
                out.write(shared,'lib/'+abi+'/libzxlaunch.so')
                with gzip.open(libs[abi],'rb') as src,out.open('lib/'+abi+'/libmihomo.so','w') as elf:shutil.copyfileobj(src,elf,1024*1024)
        execute(tool(bt,'zipalign'),'-P','16','-f','4',stage/'raw.apk',stage/'aligned.apk')
        if opt.key:
            sign=bt/'lib/apksigner.jar'
            execute(java,'-jar',sign,'sign','--ks',opt.key,'--ks-key-alias',opt.alias,'--ks-pass','env:ZX_KEY_PASS',
                '--key-pass','env:ZX_KEY_PASS','--v4-signing-enabled','false','--out',stage/'signed.apk',stage/'aligned.apk')
            execute(java,'-jar',sign,'verify','--verbose','--print-certs',stage/'signed.apk')
            shutil.copyfile(stage/'signed.apk',dest)
        else:
            print('Unsigned package. Sign with your own key before installation.')
            shutil.copyfile(stage/'aligned.apk',dest)
        execute(tool(bt,'zipalign'),'-c','-P','16','4',dest)
        with zipfile.ZipFile(dest) as z:
            assert z.testzip() is None and 'classes.dex' in z.namelist()
        print(dest,hashof(dest))
if __name__=='__main__':main()
