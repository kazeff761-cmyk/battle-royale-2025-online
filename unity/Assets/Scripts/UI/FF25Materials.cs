// FF25Materials — UNICO lugar do projeto que chama Shader.Find.
// Licao dura: shaders nao referenciados sao cortados do APK e Shader.Find
// devolve null. Por isso a cadeia SEMPRE checa null e, se nenhum shader
// existir, devolve null e quem chamou NAO troca o material (a primitiva
// fica com o material padrao, visivel). NUNCA crie Material direto de
// Shader.Find em outro arquivo — use sempre FF25Materials.
using UnityEngine;

public static class FF25Materials
{
    static Shader FindSafeShader()
    {
        Shader s = Shader.Find("Unlit/Color");
        if (s != null) return s;
        s = Shader.Find("Standard");
        if (s != null) return s;
        s = Shader.Find("Diffuse");
        if (s != null) return s;
        return null;
    }

    static Shader FindSafeTextureShader()
    {
        Shader s = Shader.Find("Unlit/Texture");
        if (s != null) return s;
        s = Shader.Find("Standard");
        if (s != null) return s;
        s = Shader.Find("Diffuse");
        if (s != null) return s;
        return null;
    }

    public static Material FromColor(Color color)
    {
        Shader s = FindSafeShader();
        if (s == null) return null;
        Material m = new Material(s);
        m.color = color;
        return m;
    }

    public static Material FromTexture(Texture2D tex)
    {
        if (tex == null) return null;
        Shader s = FindSafeTextureShader();
        if (s == null) return null;
        Material m = new Material(s);
        m.mainTexture = tex;
        return m;
    }

    public static Material Transparent(Color color)
    {
        Shader s = Shader.Find("Standard");
        if (s == null) return FromColor(color);
        Material m = new Material(s);
        m.color = color;
        m.SetFloat("_Mode", 3f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        return m;
    }

    // Aplica cor ao Renderer de um GameObject, se houver material seguro.
    // Se nao houver shader disponivel, nao faz nada (objeto continua visivel).
    public static void ApplyColor(GameObject go, Color color)
    {
        if (go == null) return;
        Renderer r = go.GetComponent<Renderer>();
        if (r == null) return;
        Material m = FromColor(color);
        if (m != null) r.material = m;
    }

    public static void ApplyTexture(GameObject go, Texture2D tex)
    {
        if (go == null) return;
        Renderer r = go.GetComponent<Renderer>();
        if (r == null) return;
        Material m = FromTexture(tex);
        if (m != null) r.material = m;
    }
}
