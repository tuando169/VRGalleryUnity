using System;
using UnityEngine;

[Serializable]
public class RoomData
{
    public SceneObject[] objects;
    public SceneImage[] images;
    public ImageFrame[] imageFrameList;
}

[Serializable]
public class SceneObject
{
    public string id;
    public string type;
    public float[] position;
    public float[] rotation;
    public float[] scale;

    public string color;
    public string albedo;
    public string normal;
    public string orm;
    public string src;
    public string[] children;
    public string parent;
    public bool transparent;
}

[Serializable]
public class SceneImage
{
    public string id;
    public string src;
    public string alt;
    public string title;
    public float[] position;
    public float[] rotation;
    public float[] scale;
}

[Serializable]
public class ImageFrame
{
    public string id;
}