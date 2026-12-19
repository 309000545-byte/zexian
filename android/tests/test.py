import os,subprocess,sys
from pathlib import Path
os.chdir(Path(__file__).resolve().parent.parent)
import importlib.util
spec=importlib.util.spec_from_file_location('zxbuild',Path.cwd()/'build.py')
b=importlib.util.module_from_spec(spec);spec.loader.exec_module(b)
cache=Path(sys.argv[1] if len(sys.argv)>1 else 'deps')
json=b.fetch('https://repo.maven.apache.org/maven2/org/json/json/20250517/json-20250517.jar',cache,'3ea61b2a06e31edf1c91134fe9106b0ebB16628be169f3db75bc7a2b06b45796'.lower())
yaml=b.fetch('https://repo.maven.apache.org/maven2/org/yaml/snakeyaml/2.5/snakeyaml-2.5.jar',cache,b.yaml_sha)
jdk=Path(os.environ['JAVA_HOME'])/'bin'
jar=Path(os.environ.get('ANDROID_SDK_ROOT') or os.environ['ANDROID_HOME'])/'platforms/android-36/android.jar'
classes=Path('build/fixture')
classes.mkdir(parents=True,exist_ok=True)
cp=os.pathsep.join(str(s) for s in [classes,json,yaml,jar])
files=[Path('src/io/zexian/client')/(name+'.java') for name in ['Catalog','Regions','Wire','Routing','Prefs','Shares']]
b.execute(b.tool(jdk,'javac'),'--release','8','-encoding','UTF-8','-cp',cp,'-d',classes,'tests/UnitTests.java',*files)
b.execute(b.tool(jdk,'java'),'-cp',cp,'io.zexian.client.UnitTests',classes)
