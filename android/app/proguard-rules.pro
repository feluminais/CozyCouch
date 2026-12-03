# Keep only what is reached by name. The app's own classes are shrunk and renamed like any other.
# The unit tests run on the JVM against the classes before R8, so these rules are checked in the r8check build's
# reports (build/outputs/mapping/r8check/) and by playing and pairing with a release build on a phone.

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
# event and log methods back. Nothing else of the library is reached by name. The AAR's own rules keep all of MPVLib
# today; these name what the native side needs should that change.
-keep class dev.jdtech.mpv.MPVLib {
    native <methods>;
    long nativeInstance;
    void eventProperty(...);
    void event(int);
    void logMessage(java.lang.String, int, java.lang.String);
}
