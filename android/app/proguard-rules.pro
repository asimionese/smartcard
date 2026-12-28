# ML Kit discovers these registrars from manifest metadata and constructs them
# reflectively. Its consumer rule keeps the class names but R8 full mode removes
# the constructors. The optimized 0.2.25 APK consequently had no OCR components.
-keepclassmembers class * implements com.google.firebase.components.ComponentRegistrar {
    public <init>();
}
