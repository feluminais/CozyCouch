# Keep only what is reached by name. The app's own classes are shrunk and renamed like any other.

# kotlinx.serialization finds a class's serializer through its companion when the type is known only at run time
# (Api.send's body). The library's own rules keep the generated serializers.
-keepattributes *Annotation*, InnerClasses
-keepclassmembers @kotlinx.serialization.Serializable class io.github.feluminais.reelcabin.** {
    *** Companion;
    kotlinx.serialization.KSerializer serializer(...);
}

# BouncyCastle's J-PAKE classes, which pairing must reach exactly as the desktop's library does.
-keep class org.bouncycastle.crypto.agreement.jpake.** { *; }

# libmpv's JNI side: libplayer.so binds MPVLib's native methods by name, reads its nativeInstance field and calls its
# event and log methods back. Nothing else of the library is reached by name.
-keep class dev.jdtech.mpv.MPVLib {
    native <methods>;
    long nativeInstance;
    void eventProperty(...);
    void event(int);
    void logMessage(java.lang.String, int, java.lang.String);
}
