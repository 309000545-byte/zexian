package io.zexian.client;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Arrays;
import java.util.zip.*;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;
import org.json.JSONObject;

final class Vault {
    private static final String ALIAS="io.zexian.client.catalog.v1";
    private static final byte[] HEADER={90,88,65,1};
    private static final int MAX=12*1024*1024;
    private final AtomicFile file;
    Vault(Context c){file=new AtomicFile(new File(c.getNoBackupFilesDir(),"vault.bin"));}
    private SecretKey key(boolean create)throws Exception{
        KeyStore store=KeyStore.getInstance("AndroidKeyStore"); store.load(null);
        SecretKey k=(SecretKey)store.getKey(ALIAS,null);
        if(k!=null)return k;
        if(!create)throw new IOException("no key");
        KeyGenerator generator=KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setRandomizedEncryptionRequired(true).build());
        return generator.generateKey();
    }
    synchronized void save(Catalog catalog,Prefs prefs)throws Exception {
        JSONObject state=new JSONObject().put("settings",prefs.encode());
        if(catalog!=null)state.put("catalog",catalog.encode());
        byte[] plain=state.toString().getBytes(StandardCharsets.UTF_8);
        if(plain.length>MAX)throw new IOException("size");
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE,key(true)); cipher.updateAAD(HEADER);
        byte[] iv=cipher.getIV();
        if(iv.length!=12)throw new IOException("iv");
        byte[] encrypted;
        try {encrypted=cipher.doFinal(plain);}finally{Arrays.fill(plain,(byte)0);}
        FileOutputStream out=file.startWrite();
        try{
            out.write(HEADER);out.write(iv);out.write(encrypted);file.finishWrite(out);
        }catch(Exception e){file.failWrite(out);throw e;}
    }
    synchronized JSONObject read()throws Exception {
        if(!file.getBaseFile().exists()&&!new File(file.getBaseFile()+".bak").exists())return null;
        if(file.getBaseFile().length()>MAX+32)throw new IOException("size");
        byte[] data=file.readFully();
        if(data.length<32||!Arrays.equals(HEADER,Arrays.copyOf(data,4)))throw new IOException("header");
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE,key(false),new GCMParameterSpec(128,data,4,12));
        cipher.updateAAD(HEADER);
        byte[] plain=cipher.doFinal(data,16,data.length-16);
        try{return new JSONObject(new String(plain,StandardCharsets.UTF_8));}
        finally{Arrays.fill(plain,(byte)0);}
    }
    synchronized void remove()throws Exception {
        KeyStore store=KeyStore.getInstance("AndroidKeyStore");store.load(null);
        if(store.containsAlias(ALIAS))store.deleteEntry(ALIAS);
        file.delete();
        if(file.getBaseFile().exists())throw new IOException("remove");
    }
}
