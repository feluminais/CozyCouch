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
